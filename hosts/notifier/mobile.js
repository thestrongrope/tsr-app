/**
 * Normalize a phone number to the digits-only form WhatsApp expects.
 * - a number with a '+' already carries its country code: only the digits are
 *   kept. The web app sends every teacher's number this way, completed from the
 *   teacher's own country (#1158).
 * - otherwise (a number typed by hand, as for a test message): strips a
 *   leading 0 and, if 10 digits, assumes an Indian number and prepends 91
 *
 * Returns '' for empty/invalid input.
 */
function formatMobile(m) {
  const raw = String(m || '').trim();
  let c = raw.replace(/\D/g, '');
  if (raw.startsWith('+')) return c;
  if (c.startsWith('0')) c = c.substring(1);
  if (c.length === 10) c = '91' + c;
  return c;
}

module.exports = { formatMobile };
