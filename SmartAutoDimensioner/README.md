# Smart Auto-Dimensioner

A Revit 2025 add-in that adds dimension strings to a plan view automatically: grid to grid, structural
columns to their grids, and doors and windows along their walls. It uses real geometric references, tags
what it created so a rerun replaces only its own dimensions, and one Undo removes a run.
Part of [Troy BIM Tools](../README.md).

![Dimension strings placed on a Snowdon Towers floor plan in one Run](docs/close-up.png)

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
| **Targets** | Doors, windows, structural columns, grids, walls and structural framing, with how many are visible in the view. Only ticked targets are dimensioned, and only they can be picked. Walls and structural framing start unticked (wall strings and close beams crowd a whole-plan run); tick them when you want them |
| **Dimension type** | The project's own linear dimension types (arc length types left out); starts on the project's default. The tool never creates a type |
| **Offset** | Distance from the elements on paper, 1/16" to 1"; the model distance is this × the view scale. **Live:** moving it moves the tool's dimensions already in the view (each move is one Undo) |
| **Scope: Pick… / Clear** | Click elements of the ticked targets, then **Finish** in the options bar (Cancel keeps the earlier picks). The selection shows orange while you pick, and Revit's own color again afterwards. Click a selected element again to deselect it. Pick… starts from your current picks. Run then dimensions only those. **Clear** goes back to every visible element |
| **Run** | Creates the strings. One Undo removes the whole run. A rerun in the same view replaces the tool's earlier dimensions there (a picked run adds to them) |
| **Remove tool dimensions** | Deletes the dimensions this tool created in the view; your own dimensions are never touched |
| **Status line** | What the last action did, e.g. "5 dimensions created"; when nothing was created, why |

### What it creates

One rule, for a Run on the whole view and for picked elements alike (a Run on the whole view is a pick of
every element of the ticked targets):

1. Each element gives its centerline: a grid its line, a wall its true center (halfway between its two
   faces, whatever its Location Line), a column both center planes, a door or window its center plane, a
   beam its axis.
2. Parallel centerlines form a group. Elements at any angle form their own group and are measured along
   that angle (two walls at 45° get their true spacing).
3. Each group is split into **rows**: the elements a dimension line can cross between two rows of walls
   (or beams), plus the columns, doors and windows on that line. A window in the first row is never
   measured to a wall of the second. Grids join every row they reach.
4. Each row gets a **center-to-center** string between neighbours and one **overall** string. Centerlines
   on the same line count once (a column on a grid is measured by the grid).

The outermost row's strings run outside the layout, center to center nearer and overall further out; the
other rows' strings run beside their own row. With only grids they sit inside the grid ends, clear of the
bubbles. Every dimension is read back after it is created and compared with the planned value (within 0.1 mm).

A wall that Revit refuses as a reference is left out of its string, and the rest of the string is kept;
the log names the wall.

### Saved with the project

Each Run saves the targets, offset and dimension type in the project (hidden, in Extensible Storage), in
the same Undo step. Whoever opens the project next starts from those settings.

### When something goes wrong

The add-in writes a log to `%LOCALAPPDATA%\TroyBimTools\SmartAutoDimensioner\logs` and one line per start
or error to Revit's journal. A bug (not a message such as "Open a plan") shows a dialog with **Copy error
report**: the add-in and Revit versions, what failed and where, and no project or file names.
