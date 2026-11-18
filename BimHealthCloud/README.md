# BIM Health Cloud

A web app that checks a Revit model's health in the cloud. You upload a `.rvt`; Autodesk Platform
Services (APS) Design Automation runs the **same rule engine** as the
[Model Health Checker](../ModelHealthChecker/) add-in inside a headless Revit 2025, and the browser shows
the model in the APS Viewer with the failing elements colored by severity. One engine, two hosts.
Part of [Troy BIM Tools](../README.md).

**Status:** complete. Runs locally only; nothing is deployed.

![The dashboard: the model colored by severity, the issue table and the score trend](docs/dashboard.gif)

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

### APS setup

1. Sign in at [aps.autodesk.com](https://aps.autodesk.com), create a developer hub and choose the **Free**
   plan (it asks for a payment method to verify you; nothing is charged on Free).
2. In the hub, create an application of type **Server-to-Server** and give it the APIs *Data Management*,
   *Model Derivative*, *Viewer* and *Automation*.
3. Fill in `.env`: the app's Client ID and Client Secret, a bucket name of your choice (unique across APS,
   lowercase) and a Design Automation nickname (letters and digits).
4. `npm run bundle`, then `npm run da:setup` once: it sets the nickname and registers the bundle and the
   `HealthCheck` activity.

The secret stays on the server; the browser only gets a short-lived `viewables:read` token for the
Viewer. Everything runs on `127.0.0.1` only. Upload only Autodesk's sample models or your own test
models, never a client's model: they are stored in your APS bucket (kept 30 days).

## The dashboard

Open `http://127.0.0.1:5173`, pick a `.rvt` and upload it; the model page follows the job until the check is
done. It then shows the score with its change since the previous scan, the counts per severity, the score
trend, the model in the APS Viewer with every element colored by its worst issue (critical red, warning
amber, info blue; the legend turns each color on and off), and the issue table (filter by severity,
category or text; sort by any column). Clicking an issue selects its element, isolates it with the rest of
the model ghosted and zooms to it; clicking an element in the model highlights its issues in the table.
**Usage** lists this month's metered APS calls and the budget.

## Rule sets and desktop scans

A check uses the **Default** rule set, the Model Health Checker's own `DefaultRules/default-rules.json`,
or a rule file you upload on the home page (the Health Checker's format, schema 1; comments and trailing
commas are fine). An upload is checked by the engine's rules first (`shared/ruleSet.ts`, kept in step with
the C# parser by shared test cases): a file with any rule the engine would skip is refused, with the
engine's message for each problem. A file with the same `"name"` replaces the stored one. Pick the rule set
when you upload a model or click "Check again".

A scan made in Revit with the add-in can be added to a model's trend: in the add-in choose Export →
"Scan result for BIM Health Cloud (*.json)", then "Import a desktop scan" on the model page. It shows as a
hollow dot marked "desktop". A scan whose model title doesn't match is only imported after you confirm;
the same scan isn't imported twice.

When something fails, the page says what and why: a file that isn't a Revit model, a translation that
failed (with Model Derivative's messages), a failed work item (with what its report says: the Revit
exception and the error lines), a job waiting for budget, APS not configured, or the server not running.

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

Uses Node's built-in SQLite (`node:sqlite`), so there is no native package to build. The database is
`db/health.db`; `HEALTH_DB` in `.env` points the server at another file (a demo copy, say).

Other routes: `GET /api/rule-sets`, `POST /api/rule-sets?fileName=` (the rule file as text),
`POST /api/models/:id/scans` (`{ "ruleSet": "…" }`), `POST /api/models/:id/scans/import` (a desktop
`ScanResult`; `?anyway=1` for another model's scan).
