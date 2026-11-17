# BIM Health Cloud

A web app that checks a Revit model's health in the cloud. You upload a `.rvt`; Autodesk Platform
Services (APS) Design Automation runs the **same rule engine** as the
[Model Health Checker](../ModelHealthChecker/) add-in inside a headless Revit 2025, and the browser shows
the model in the APS Viewer with the failing elements colored by severity. One engine, two hosts.
Part of [Troy BIM Tools](../README.md).

**Status:** in progress. The app and the bundle build; APS calls come next.

| Folder | What it is |
|--------|------------|
| `client/` | React + TypeScript (Vite): pages, Viewer panel, issue table |
| `server/` | Node.js + TypeScript (Fastify): APS calls, jobs, storage; the APS secret never leaves it |
| `shared/` | Types used by both |
| `bundle/` | .NET 8 Design Automation app bundle that runs the health engine in Revit 2025 |

## Run locally

Requires Node.js 24 or newer; the bundle needs the .NET 8 SDK and Revit 2025 installed (for `RevitAPI.dll`).

```
npm install
copy .env.example .env      # APS values can stay empty for now
npm run dev                 # http://127.0.0.1:5173
dotnet build bundle
```

Everything runs on `127.0.0.1` only.
