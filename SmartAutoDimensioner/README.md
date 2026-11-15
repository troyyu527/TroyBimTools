# Smart Auto-Dimensioner

A Revit 2025 add-in that adds dimension strings to a plan view automatically: grid to grid, structural
columns to their grids, and doors and windows along their walls. It uses real geometric references, tags
what it created so a rerun replaces only its own dimensions, and one Undo removes a run.
Part of [Troy BIM Tools](../README.md).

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

Open a floor, ceiling or structural plan, then **Troy BIM Tools → Dimension Pane**. The pane stays beside
the view; **Refresh** reads the active view.

| Part of the pane | What it does |
|------------------|--------------|
| **Targets** | Doors, windows, structural columns and grids, with how many are visible in the view |
| **Dimension type** | The project's linear dimension types; starts on the project's default |
| **Offset** | Distance from the elements in paper millimetres (2–20); the model distance is this × the view scale |
| **Scope: Pick… / All** | Pick grids, walls, columns, doors or windows in the view and click Finish: Run dimensions only those. **All** goes back to every visible target |
| **Preview: Show / Hide** | Draws the planned strings in the view as temporary graphics; nothing is created. It follows the offset and targets while shown |
| **Run** | Creates the strings. One Undo removes the whole run. A rerun in the same view replaces the tool's earlier dimensions there (a picked run adds to them) |
| **Remove tool dimensions** | Deletes the dimensions this tool created in the view; your own dimensions are never touched |
| **Report** | Each string Revit refused and each element left out, with the reason |

### What it creates

- **Grids:** per grid direction, an overall and a bay string near both ends of the grids; rotated grids
  are dimensioned in their own direction.
- **Structural columns:** columns off the grid lines get a string from their centers to the nearest grid
  on each side. Columns on the grid lines have nothing to dimension and are listed in the report.
- **Doors and windows:** per wall, a string from the wall's end faces through each opening's center, on
  the outer side of the wall. Where a wall end can't be dimensioned to (some layered exterior walls), the
  string leaves that end out and says so in its name.

Every dimension is read back after it is created and compared with the planned value (within 0.1 mm).
