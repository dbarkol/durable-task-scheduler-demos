# Prior Authorization Frontend

React + TypeScript frontend for the Azure Durable Task Scheduler prior-authorization demo.

## Run locally

```bash
npm install
npm run dev
```

The app reads its REST API base URL from `VITE_API_BASE_URL` and defaults to `http://localhost:5080`.

## Point at another backend

Create a local `.env` file (or set the variable in your shell):

```bash
VITE_API_BASE_URL=http://localhost:5080
```

This REST seam keeps the UI backend-agnostic so a future Python backend can be swapped in without changing frontend code.

## Production build

```bash
npm run build
```
