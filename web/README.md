# Frontend

Use Node.js 26 LTS, version 26.13.0 or later within the 26.x line.
The `.nvmrc` selects 26.13.1 for nvm users.

From `web/`:

```sh
npm ci
npm run dev
npm run lint
npm test -- --run
npm run build
```

The production build type-checks TypeScript before building with Vite. Tests
mock authentication and the learning API; no credentials or services are
needed for the checks.

For local use, copy `.env.example` to `.env.local` and set
`VITE_SUPABASE_URL` to the Supabase project URL and `VITE_SUPABASE_ANON_KEY`
to its public anon key. These values are included in the browser bundle: never
use a service-role key or other secret. Configure the API to trust the same
project as described in the root README. Email confirmation may be required
before a newly registered user can sign in.

Set `API_PROXY_TARGET` to the local API origin for the Vite development server,
then restart it. The browser sends `/api/v1` requests to the same origin; the
proxy forwards them to the API. In production, configure the hosting reverse
proxy to route `/api/v1` to the API over HTTPS. The source text is sent only to
that API, not to Supabase Auth or browser storage.

## Knowledge review

Choose **Review knowledge** under a saved source to load its concepts,
relationships, evidence, flags, status, and exposed review history. From there,
you can process the source, correct knowledge, accept or reject it, or request
clarification. Concept application evidence must be an exact excerpt from the
original source. The UI displays the API's 503 response when processing is
unavailable; it does not send source text to an AI provider directly.
