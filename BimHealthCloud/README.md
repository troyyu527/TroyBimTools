# BIM Health Cloud

A web app that checks a Revit model's health in the cloud. You upload a `.rvt`; Autodesk Platform
Services (APS) Design Automation runs the **same rule engine** as the
[Model Health Checker](../ModelHealthChecker/) add-in inside a headless Revit 2025, and the browser shows
the model in the APS Viewer with the failing elements colored by severity. One engine, two hosts.
Part of [Troy BIM Tools](../README.md).

**Status:** in progress. The server pipeline works end to end (upload → translate → check → store, with a
usage log and a budget); the dashboard comes next.

| Folder | What it is |
|--------|------------|
| `client/` | React + TypeScript (Vite): pages, Viewer panel, issue table |
| `server/` | Node.js + TypeScript (Fastify): APS calls, jobs, storage; the APS secret never leaves it |
| `shared/` | Types used by both: API answers, job states, the scan-result schema, APS rates |
| `db/` | `schema.sql` for the local SQLite database (`db/health.db`, created at the first start) |
| `bundle/` | .NET 8 Design Automation app bundle that runs the health engine in Revit 2025 |

## Run locally

Requires Node.js 24 or newer; the bundle needs the .NET 8 SDK and Revit 2025 installed (for `RevitAPI.dll`).

```
npm install
copy .env.example .env      # then fill in your APS app's values (below)
npm run dev                 # http://127.0.0.1:5173
npm run bundle              # builds bundle/bin/HealthBundle.zip for Design Automation
npm run da:setup            # registers the nickname, the bundle and the HealthCheck activity (after each bundle)
npm run aps:smoke -- <model.rvt>   # one real run of the whole pipeline; prints stage times and usage
```

The bundle runs the Model Health Checker's own engine (`../ModelHealthChecker/Engine`) in Autodesk's
headless Revit 2025 and writes `scan-result.json`, the same format the add-in exports
(`shared/scan-result.schema.json`). It only reads the model.

`.env` needs an APS **Server-to-Server** app (Client Credentials) in a developer hub on the APS Free
plan: its Client ID and Secret, a bucket name of your choice (unique across APS, lowercase) and a
Design Automation nickname (letters and digits). The secret stays on the server; the browser only gets a
short-lived `viewables:read` token for the Viewer. Everything runs on `127.0.0.1` only.

## How a check runs

`POST /api/models?name=<file>.rvt` with the file as the body (`application/octet-stream`, up to 200 MB) starts
a job: the server uploads the model to its OSS bucket, translates it to SVF2 for the Viewer, runs the
`HealthCheck` work item, validates `scan-result.json` against the schema and stores the scan in SQLite.
The job's state (`GET /api/jobs/:id`) is saved after every step, so a restarted server continues where it
stopped. Uploading the same file again reuses its translation.

Only translations and work items are metered by APS. Each one passes a budget check first and is logged
(`GET /api/usage`). The app allows itself a small number of each per month (`shared/rates.ts`); past that,
`BUDGET_TOKENS` in `.env` decides how many paid Flex tokens it may use. The default is 0: free tier only, and a
job that would go over waits as "blocked" until the budget is raised (`POST /api/jobs/:id/resume`) or the
month changes.

Uses Node's built-in SQLite (`node:sqlite`), so there is no native package to build.
