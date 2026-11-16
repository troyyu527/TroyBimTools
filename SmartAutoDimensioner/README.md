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
| **Targets** | Doors, windows, structural columns, grids, walls and structural framing, with how many are visible in the view. Only ticked targets are dimensioned, and only they can be picked |
| **Dimension type** | The project's linear dimension types; starts on the project's default |
| **Offset** | Distance from the elements on paper, 1/16" to 1"; the model distance is this × the view scale. **Live:** moving it moves the tool's dimensions already in the view (each move is one Undo) |
| **Scope: Pick… / Clear** | Click elements of the ticked targets, then **Finish** in the options bar (Cancel keeps the earlier picks). Click a selected element again to deselect it. Pick… starts from your current picks. Run then dimensions only those. **Clear** goes back to every visible element |
| **Run** | Creates the strings. One Undo removes the whole run. A rerun in the same view replaces the tool's earlier dimensions there (a picked run adds to them) |
| **Remove tool dimensions** | Deletes the dimensions this tool created in the view; your own dimensions are never touched |
| **Status line** | What the last action did, e.g. "5 dimensions created"; when nothing was created, why |

### What it creates

One rule, for a Run on the whole view and for picked elements alike (a Run on the whole view is a pick of
every element of the ticked targets):

1. Each element gives its centerline: a grid its line, a wall its location line, a column both center
   planes, a door or window its center plane, a beam its axis.
2. Parallel centerlines form a group (rotated elements form their own).
3. Each group gets a **center-to-center** string between neighbours and one **overall** string. Centerlines
   on the same line count once (a column on a grid is measured by the grid).

The strings run beside the elements: above vertical centerlines, left of horizontal ones, center to center
nearer and overall outside. With only grids they sit inside the grid ends, clear of the bubbles.

Every dimension is read back after it is created and compared with the planned value (within 0.1 mm).
