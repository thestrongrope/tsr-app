# The WhatsApp gateway (hosts/notifier). Node 24 on Debian slim: the base image ships node and npm, but no git and no curl,
# so the health check uses node's own fetch. Verified with docker run on 8 Dec 2026.
FROM node:24-bookworm-slim

WORKDIR /app

COPY package.json package-lock.json ./
# npm is needed for this step only; its own packages are not patched with ours, so it does not stay in the image.
RUN npm ci --omit=dev --no-audit --no-fund && rm -rf /usr/local/lib/node_modules/npm /usr/local/bin/npm /usr/local/bin/npx

COPY . ./

# The session files live here: mount a volume on it, or the device must be linked again at every start.
RUN mkdir -p /app/whatsapp-auth && chown -R node:node /app

USER node

ENV NODE_ENV=production \
    PORT=3000 \
    WHATSAPP_AUTH_DIR=/app/whatsapp-auth

EXPOSE 3000

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
  CMD ["node", "-e", "fetch('http://127.0.0.1:3000/healthz',{signal:AbortSignal.timeout(3000)}).then(r=>process.exit(r.ok?0:1),()=>process.exit(1))"]

CMD ["node", "server.js"]
