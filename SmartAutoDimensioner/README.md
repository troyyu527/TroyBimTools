# Smart Auto-Dimensioner

A Revit 2025 add-in that adds dimension strings to a plan view automatically: grid to grid, structural
columns to their grids, and doors and windows along their walls. It uses real geometric references, tags
what it created so a rerun replaces only its own dimensions, and one Undo removes a run.
Part of [Troy BIM Tools](../README.md).

*In development: the pane shows the active view and the targets in it; dimensioning comes next.*

## Build and load

Requires Revit 2025 and the .NET 8 SDK or newer. Close Revit first (it locks the add-in DLL), then:

```
dotnet build
```

A Debug build also writes a manifest to `%APPDATA%\Autodesk\Revit\Addins\2025\` that points at the
built DLL; `dotnet clean` removes it. Start Revit 2025 and open a model: the add-in is on the
**Troy BIM Tools** tab, panel **Dimensions**. Revit asks once per unsigned add-in whether to load it;
choose **Always Load**.

## Using it

**Troy BIM Tools → Dimension Pane** shows the pane beside the view (open a model first). **Refresh** reads
the active view: a floor, ceiling or structural plan shows its scale and how many grids, structural
columns, doors and windows are visible in it; any other view says it can't be dimensioned.
