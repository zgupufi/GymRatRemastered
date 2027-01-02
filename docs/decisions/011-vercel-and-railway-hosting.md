# 011: The site runs on Vercel and Railway

Status: accepted. Replaces [007](007-free-deployment.md).

## Context

007 planned free hosting on Cloudflare Pages, Render and Neon. That setup was never used. The app went online on Vercel and Railway instead.

## Decision

- Vercel serves the built frontend. `frontend/vercel.json` forwards `/api/*` to the API and sends every other path to `index.html`, so a reload on a client route works.
- The API and PostgreSQL run on Railway.
- The browser only talks to the site's own origin. The refresh cookie therefore belongs to the site, and `SameSite=Strict` works, also in Safari ([README](../../README.md), "Sessions and refresh tokens"). The Vercel project needs `VITE_API_BASE_URL` empty, and the site's address stays in `Cors:AllowedOrigins`.
- The nightly database backup runs from a separate private repository, because artifacts of a public repository can be downloaded by anyone ([infra/backup](../../infra/backup/README.md)).

## Consequences

- If the API's Railway address changes, the destination in `frontend/vercel.json` changes with it.
- The API sits behind Railway's proxy, so the proxy must be listed in `ForwardedHeaders:TrustedNetworks`. Without it the API sees one client address and sends no HSTS header.
- The free-tier reasoning of 007 (sleeping service, free hours, Neon restore window) does not apply.
