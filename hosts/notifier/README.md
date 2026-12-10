# hosts/notifier: the WhatsApp gateway

A small Node service (Express, Baileys) that holds the linked WhatsApp session and sends one message. It has no database and no
reminder rules: those are in the API (`domains/notifications`), which calls it as `TSR_NOTIFIER_URL`. It has no authentication, so it
is never published: only the other services of the compose network reach it (`docs/deployment.md`).

## Routes

| Route | Answer |
|---|---|
| `GET /healthz` | `{ok: true}` |
| `GET /status` | `{connected, awaiting_qr, qr_age_seconds, last_seen}` |
| `GET /qr` | `{qr, generated_seconds_ago}`, or 404 `{error}` when there is none |
| `POST /relink`, `POST /logout` | `{ok: true}`, or 500 `{error}` |
| `POST /send` `{mobile, text}` | `{ok, mobile}`; 400 unusable message (missing field, invalid number), 409 WhatsApp not linked, 500 the send failed or timed out (30 s) |

Any other route is 404. A number with a `+` keeps its country code; ten digits without one are read as Indian (`mobile.js`).

## Settings

| Name | Default | Meaning |
|---|---|---|
| `PORT` | 3000 | listen port |
| `WHATSAPP_AUTH_DIR` | `/app/whatsapp-auth` | the session files (a volume in production) |
| `NOTIFIER_DISABLE_WHATSAPP` | unset | `1` starts without a session: no QR, no send (dev and test stacks) |

## Test

`cd hosts/notifier && npm ci && npm test` (`node --test`; WhatsApp is disabled, the manager is stubbed where a send is needed).
Build: `docker build -f hosts/notifier/Dockerfile hosts/notifier`.
