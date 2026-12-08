// The WhatsApp gateway: the linked session and sending one message. No database; the reminder rules live in the API
// (domains/notifications), which calls this service over the compose network. There is no authentication here: the service
// must never be published (docs/deployment.md).
const express = require('express');
const baileys = require('./baileys-manager');
const { formatMobile } = require('./mobile');

const PORT = parseInt(process.env.PORT || '3000', 10);

const app = express();
app.use(express.json({ limit: '256kb' }));

app.get('/healthz', (_req, res) => res.json({ ok: true }));

app.get('/status', (_req, res) => res.json(baileys.status()));

app.get('/qr', (_req, res) => {
  const qr = baileys.getQr();
  if (!qr) return res.status(404).json({ error: 'no qr available' });
  res.json({ qr, generated_seconds_ago: baileys.status().qr_age_seconds });
});

app.post('/relink', async (_req, res) => {
  try {
    await baileys.relink();
    res.json({ ok: true });
  } catch (e) {
    res.status(500).json({ error: e.message });
  }
});

app.post('/logout', async (_req, res) => {
  try {
    await baileys.logout();
    res.json({ ok: true });
  } catch (e) {
    res.status(500).json({ error: e.message });
  }
});

// Send one WhatsApp message. The status codes are the contract: the caller decides from them whether a failure is the
// recipient's problem or ours.
//   400  this message is unusable (recipient's problem)
//   409  WhatsApp is not linked (our problem)
//   500  the send itself failed or timed out (our problem)
app.post('/send', async (req, res) => {
  const { mobile, text } = req.body || {};

  if (!mobile || !text) {
    return res.status(400).json({ error: 'mobile and text are required' });
  }

  // The one place a number is normalised.
  const formatted = formatMobile(mobile);
  if (!formatted) {
    return res.status(400).json({ error: 'invalid mobile number' });
  }

  if (!baileys.status().connected) {
    return res.status(409).json({ error: 'WhatsApp not connected' });
  }

  try {
    await baileys.sendText(formatted, text);
    res.json({ ok: true, mobile: formatted });
  } catch (err) {
    // sendText throws 'WhatsApp not connected' if the session dropped after the check above.
    res.status(500).json({ error: err.message });
  }
});

function start() {
  const server = app.listen(PORT, () => {
    console.log(`[notifier] listening on :${PORT}`);
    if (process.env.NOTIFIER_DISABLE_WHATSAPP === '1') {
      // Scanning a fresh QR on a stack that must not send would link it as a new device and evict the real session.
      console.log('[baileys] start skipped: NOTIFIER_DISABLE_WHATSAPP=1');
      return;
    }
    baileys.start().catch((err) => {
      console.error('[baileys] start error:', err.message);
    });
  });
  return server;
}

if (require.main === module) start();

module.exports = { app };
