# Troy BIM Tools

Revit 2025 add-ins and an Autodesk Platform Services (APS) app that show automation across the Revit API:
parameters, sheets, dimensions, model checking, running the same checking engine in the cloud, and an
offline AI assistant inside Revit.

**Status:** complete (November 2026). Built and checked in Revit 2025; the sample models and the indexed
building-code PDFs are not included in this repository.

| Project | What it does |
|---------|--------------|
| `ModelHealthChecker/` | Rule-based model checks for architecture, structure and MEP: a dockable results pane with a health score, colors in the view, live re-checks and an Excel report |
| `ParameterSyncPro/` | Round-trips element parameters to Excel with a preview before any change |
| `AutoSheetGenerator/` | Creates sheets with title blocks and views from a list, and exports PDF/DWG |
| `SmartAutoDimensioner/` | Places dimension strings for grids, walls and openings in the active view |
| `BimHealthCloud/` | Web app: upload a model, view it in 3D and check it in the cloud with Design Automation |
| `RevitAiAgent/` | An offline AI assistant in Revit: a local model, the project's own MCP server, and every change previewed before it is applied |
| `Common/` | Code shared by the add-ins |

## Build

Requires Revit 2025 installed (for `RevitAPI.dll`) and the .NET 8 SDK or newer.

```
dotnet build TroyBimTools.slnx
```

BIM Health Cloud's web app also needs Node.js 24: see [its README](BimHealthCloud/README.md).
