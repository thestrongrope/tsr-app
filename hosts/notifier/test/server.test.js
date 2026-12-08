const test = require('node:test');
const assert = require('node:assert/strict');

// Before the server is loaded: WhatsApp never starts in a test.
process.env.NOTIFIER_DISABLE_WHATSAPP = '1';

const baileys = require('../baileys-manager');
const { app } = require('../server');

let server;
let base;

test.before(async () => {
  server = app.listen(0, '127.0.0.1');
  await new Promise((resolve) => server.once('listening', resolve));
  base = `http://127.0.0.1:${server.address().port}`;
});

test.after(() => new Promise((resolve) => server.close(resolve)));

async function call(method, path, body) {
  const res = await fetch(base + path, {
    method,
    headers: body === undefined ? {} : { 'content-type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
    signal: AbortSignal.timeout(5000),
  });
  const text = await res.text();
  const isJson = (res.headers.get("content-type") || "").includes("json");
  return { status: res.status, json: isJson ? JSON.parse(text) : text };
}

// Replaces the manager's members for one test and puts them back after it.
function stubBaileys(t, stubs) {
  for (const [name, value] of Object.entries(stubs)) {
    const original = baileys[name];
    baileys[name] = value;
    t.after(() => { baileys[name] = original; });
  }
}

test('GET /healthz answers ok', async () => {
  assert.deepEqual(await call('GET', '/healthz'), { status: 200, json: { ok: true } });
});

test('GET /status with WhatsApp disabled: not connected, no qr, never seen', async () => {
  assert.deepEqual(await call('GET', '/status'), {
    status: 200,
    json: { connected: false, awaiting_qr: false, qr_age_seconds: null, last_seen: null },
  });
});

test('GET /qr with no qr is 404 and says so', async () => {
  assert.deepEqual(await call('GET', '/qr'), { status: 404, json: { error: 'no qr available' } });
});

test('GET /qr with a qr answers it and its age', async (t) => {
  stubBaileys(t, { getQr: () => 'qr-text', status: () => ({ qr_age_seconds: 7 }) });
  assert.deepEqual(await call('GET', '/qr'), { status: 200, json: { qr: 'qr-text', generated_seconds_ago: 7 } });
});

test('POST /relink and POST /logout answer ok when the manager succeeds (a no-op with WhatsApp disabled)', async () => {
  assert.deepEqual(await call('POST', '/relink', {}), { status: 200, json: { ok: true } });
  assert.deepEqual(await call('POST', '/logout', {}), { status: 200, json: { ok: true } });
});

test('POST /relink and POST /logout answer 500 with the error text when the manager fails', async (t) => {
  stubBaileys(t, {
    relink: async () => { throw new Error('relink broke'); },
    logout: async () => { throw new Error('logout broke'); },
  });
  assert.deepEqual(await call('POST', '/relink', {}), { status: 500, json: { error: 'relink broke' } });
  assert.deepEqual(await call('POST', '/logout', {}), { status: 500, json: { error: 'logout broke' } });
});

test('POST /send without a mobile or without a text is 400', async () => {
  const expected = { status: 400, json: { error: 'mobile and text are required' } };
  assert.deepEqual(await call('POST', '/send', { text: 'hello' }), expected);
  assert.deepEqual(await call('POST', '/send', { mobile: '9000000001' }), expected);
  assert.deepEqual(await call('POST', '/send', {}), expected);
  assert.deepEqual(await call('POST', '/send'), expected);
});

test('POST /send with a number that formats to nothing is 400', async () => {
  assert.deepEqual(await call('POST', '/send', { mobile: 'abc', text: 'hello' }), {
    status: 400,
    json: { error: 'invalid mobile number' },
  });
});

test('POST /send while WhatsApp is not connected is 409', async () => {
  assert.deepEqual(await call('POST', '/send', { mobile: '9000000001', text: 'hello' }), {
    status: 409,
    json: { error: 'WhatsApp not connected' },
  });
});

test('POST /send when connected sends to the formatted number and answers it', async (t) => {
  const sent = [];
  stubBaileys(t, {
    status: () => ({ connected: true }),
    sendText: async (mobile, text) => { sent.push([mobile, text]); },
  });
  assert.deepEqual(await call('POST', '/send', { mobile: '9000000001', text: 'hello' }), {
    status: 200,
    json: { ok: true, mobile: '919000000001' },
  });
  assert.deepEqual(sent, [['919000000001', 'hello']]);
});

test('POST /send answers 500 with the error text when the send throws', async (t) => {
  stubBaileys(t, {
    status: () => ({ connected: true }),
    sendText: async () => { throw new Error('send broke'); },
  });
  assert.deepEqual(await call('POST', '/send', { mobile: '9000000001', text: 'hello' }), {
    status: 500,
    json: { error: 'send broke' },
  });
});

test('sendText gives up with an error when WhatsApp does not answer in time', async () => {
  const slow = new Promise(() => {});
  const manager = Object.create(baileys);
  manager.connected = true;
  manager.sock = { sendPresenceUpdate: () => slow, sendMessage: () => slow };
  manager.sendTimeoutMs = 50;
  await assert.rejects(manager.sendText('919000000001', 'hello'), /timed out/);
});

test('the routes of the old notifier that need a database are gone: 404', async () => {
  const gone = [
    ['GET', '/reminders'],
    ['PUT', '/reminders/1'],
    ['GET', '/last-run'],
    ['GET', '/recent-runs'],
    ['POST', '/run-weekly'],
    ['GET', '/runs/1'],
    ['GET', '/runs/1/messages'],
    ['POST', '/send-test'],
  ];
  for (const [method, path] of gone) {
    const body = method === 'GET' ? undefined : {};
    assert.equal((await call(method, path, body)).status, 404, `${method} ${path}`);
  }
});
