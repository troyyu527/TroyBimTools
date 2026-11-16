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
| **Offset** | Distance from the elements on paper, 1/16" to 1"; the model distance is this × the view scale. **Live:** moving it moves the tool's dimensions already in the view (each move is one Undo) |
| **Scope: Pick… / Clear** | Click grids, walls, columns, doors or windows: picked ones turn orange; click one again to remove it; **Esc** when done. Run then dimensions only those, whatever is ticked under Targets. Pick… starts from your current picks. **Clear** goes back to every visible target |
| **Run** | Creates the strings. One Undo removes the whole run. A rerun in the same view replaces the tool's earlier dimensions there (a picked run adds to them) |
| **Remove tool dimensions** | Deletes the dimensions this tool created in the view; your own dimensions are never touched |
| **Status line** | What the last action did, e.g. "27 dimensions created, 2 skipped" |

### What it creates

- **Grids:** per grid direction, an overall and a bay string near both ends of the grids; rotated grids
  are dimensioned in their own direction.
- **Picked columns:** a string through the picked columns in each row (column to column); with picked grids too,
  the grids join the string (column to grid and column to column).
- **Structural columns:** columns off the grid lines get a string from their centers to the nearest grid
  on each side. Columns on the grid lines have nothing to dimension and are listed in the report.
- **Doors and windows:** per wall, a string from the wall's end faces through each opening's center, on
  the outer side of the wall. Where a wall end can't be dimensioned to (some layered exterior walls), the
  string leaves that end out and says so in its name.

Every dimension is read back after it is created and compared with the planned value (within 0.1 mm).
