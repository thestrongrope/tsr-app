const {
  DisconnectReason,
  fetchLatestBaileysVersion,
  makeCacheableSignalKeyStore,
  makeWASocket,
  useMultiFileAuthState,
} = require('@whiskeysockets/baileys');
const pino = require('pino');
const fs = require('fs');
const fsAsync = require('fs/promises');
const path = require('path');

const AUTH_DIR = process.env.WHATSAPP_AUTH_DIR || '/app/whatsapp-auth';
const RECONNECT_DELAY_MS = 5000;
const RESTART_AFTER_PAIR_DELAY_MS = 1500;
const VERSION_FETCH_TIMEOUT_MS = 10000;
const SEND_TIMEOUT_MS = 30000;
const logger = pino({ level: 'silent' });

class BaileysManager {
  constructor() {
    this.sock = null;
    this.connected = false;
    this.qr = null;
    this.qrTimestamp = null;
    this.lastSeen = null;
    this.starting = false;
    this.stopping = false;
    // Track pending reconnect timer so relink/logout can cancel it,
    // otherwise an in-flight reconnect can spawn a second socket
    // mid-relink and clobber the QR we just generated.
    this.reconnectTimer = null;
    // How long one send may take before it fails; a field so a test can shorten it.
    this.sendTimeoutMs = SEND_TIMEOUT_MS;
  }

  _scheduleReconnect(delay) {
    if (this.reconnectTimer) clearTimeout(this.reconnectTimer);
    this.reconnectTimer = setTimeout(() => {
      this.reconnectTimer = null;
      this.start().catch((e) => console.error('[baileys] restart error:', e));
    }, delay);
  }

  _cancelReconnect() {
    if (this.reconnectTimer) {
      clearTimeout(this.reconnectTimer);
      this.reconnectTimer = null;
    }
  }

  async start() {
    // Hard gate: when WhatsApp auth is disabled (local dev), every entry
    // path into start() is a no-op — server boot, /relink, and the
    // _scheduleReconnect() callback after a disconnect. Without this,
    // a stale socket from before the disable flag was set would keep
    // logging "[baileys] disconnected, code=..." on every reconnect.
    if (process.env.NOTIFIER_DISABLE_WHATSAPP === '1') return;
    if (this.starting || this.sock) return;
    this.starting = true;
    try {
      await fsAsync.mkdir(AUTH_DIR, { recursive: true });
      const { state, saveCreds } = await useMultiFileAuthState(AUTH_DIR);
      const { version, isLatest } = await fetchLatestBaileysVersion({ timeout: VERSION_FETCH_TIMEOUT_MS });
      if (!isLatest) console.warn('[baileys] latest version not fetched, using the bundled one');

      const sock = makeWASocket({
        version,
        auth: {
          creds: state.creds,
          keys: makeCacheableSignalKeyStore(state.keys, logger),
        },
        logger,
        generateHighQualityLinkPreview: false,
        syncFullHistory: false,
      });
      this.sock = sock;

      sock.ev.on('creds.update', saveCreds);
      sock.ev.on('connection.update', (u) => this._onConnectionUpdate(u));
    } finally {
      this.starting = false;
    }
  }

  async _onConnectionUpdate({ connection, lastDisconnect, qr }) {
    if (qr) {
      this.qr = qr;
      this.qrTimestamp = Date.now();
      this.connected = false;
      console.log('[baileys] QR generated');
    }
    if (connection === 'open') {
      this.connected = true;
      this.qr = null;
      this.qrTimestamp = null;
      this.lastSeen = new Date().toISOString();
      console.log('[baileys] connected');
      return;
    }
    if (connection === 'close') {
      this.connected = false;
      this.sock = null;
      const code = lastDisconnect?.error?.output?.statusCode ?? lastDisconnect?.error?.status;
      console.log('[baileys] disconnected, code=', code);
      if (this.stopping) return;

      // The QR is bound to the socket that just died — a scan of it can never
      // complete. Clearing it stops /status reporting awaiting_qr and /qr
      // serving a dead code until the next socket emits a fresh one.
      //
      // Must stay below the stopping guard: relink() and logout() null these
      // themselves, and a late close from the old socket firing mid-relink
      // would otherwise clobber the QR the new socket just generated.
      this.qr = null;
      this.qrTimestamp = null;

      if (code === DisconnectReason.loggedOut) {
        // Session invalidated remotely (user unlinked, or cred mismatch).
        // Clear creds so a fresh QR is generated on restart.
        await this._clearAuthFiles();
        this._scheduleReconnect(RESTART_AFTER_PAIR_DELAY_MS);
      } else if (code === 515) {
        // Stream restart requested after pairing — creds saved, just reconnect.
        this._scheduleReconnect(RESTART_AFTER_PAIR_DELAY_MS);
      } else {
        // Network blip, server restart, etc. Back off and retry.
        this._scheduleReconnect(RECONNECT_DELAY_MS);
      }
    }
  }

  async _clearAuthFiles() {
    try {
      const entries = await fsAsync.readdir(AUTH_DIR, { withFileTypes: true });
      await Promise.all(
        entries
          .filter((e) => e.isFile())
          .map((e) => fsAsync.rm(path.join(AUTH_DIR, e.name), { force: true }))
      );
    } catch {
      // ignore — directory may not exist yet
    }
  }

  async _closeSocket() {
    this._cancelReconnect();
    try { this.sock?.ws?.close(); } catch {}
    try { this.sock?.end(); } catch {}
    this.sock = null;
  }

  async relink() {
    this.stopping = true;
    await this._closeSocket();
    this.connected = false;
    this.qr = null;
    this.qrTimestamp = null;
    await this._clearAuthFiles();
    this.stopping = false;
    await this.start();
  }

  async logout() {
    this.stopping = true;
    this._cancelReconnect();
    try { await this.sock?.logout(); } catch {}
    await this._closeSocket();
    this.connected = false;
    this.qr = null;
    this.qrTimestamp = null;
    await this._clearAuthFiles();
    this.stopping = false;
  }

  status() {
    return {
      connected: this.connected,
      awaiting_qr: !!this.qr,
      qr_age_seconds: this.qrTimestamp
        ? Math.floor((Date.now() - this.qrTimestamp) / 1000)
        : null,
      last_seen: this.lastSeen,
    };
  }

  getQr() {
    return this.qr;
  }

  async sendText(mobile, text) {
    if (!this.connected || !this.sock) {
      throw new Error('WhatsApp not connected');
    }
    const digits = String(mobile).replace(/\D/g, '');
    if (!digits) throw new Error('invalid mobile number');
    const jid = `${digits}@s.whatsapp.net`;
    const sock = this.sock;
    await this._withTimeout(async () => {
      await sock.sendPresenceUpdate('composing', jid);
      await sock.sendMessage(jid, { text });
      await sock.sendPresenceUpdate('paused', jid);
    });
  }

  // Fails with 'send timed out' when the work does not finish in sendTimeoutMs; the work itself cannot be cancelled.
  async _withTimeout(work) {
    let timer;
    const timeout = new Promise((_resolve, reject) => {
      timer = setTimeout(() => reject(new Error('send timed out')), this.sendTimeoutMs);
    });
    try {
      await Promise.race([work(), timeout]);
    } finally {
      clearTimeout(timer);
    }
  }
}

module.exports = new BaileysManager();
