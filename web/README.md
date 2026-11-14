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

The production build type-checks TypeScript before building with Vite. The
frontend is a standalone foundation; no backend or credentials are required.
Future API integrations should use versioned `/api/v1` endpoints.
