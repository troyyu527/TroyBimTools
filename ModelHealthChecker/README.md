# Model Health Checker

A Revit 2025 add-in that checks a model against rules and lists the issues with a health score. It
**only checks**: it never changes model data. You fix issues yourself in Revit, then scan again (or
leave **Live** on). Part of [Troy BIM Tools](../README.md).

No AI is involved: every issue comes from a fixed rule or a built-in check, and the score is a formula.

![Issues colored in the view by severity, with the results pane and health score](docs/colors-in-view.png)

## Build and load

Requires Revit 2025 and the .NET 8 SDK or newer. Close Revit first (it locks the add-in DLL), then:

```
dotnet build
```

A Debug build also writes a manifest to `%APPDATA%\Autodesk\Revit\Addins\2025\` that points at the
built DLL; `dotnet clean` removes it. Start Revit 2025: the add-in is on the **Troy BIM Tools** tab.
Revit asks once per unsigned add-in whether to load it; choose **Always Load**.

## Using the pane

Open a model, then **Troy BIM Tools → Health Pane**. The button is greyed out until a model is open.
The pane is hidden until you open it the first time; after that Revit remembers whether you left it
open or closed. It docks on the right; drag its title to move it.

| Control | What it does |
|---|---|
| Scope (Whole model / Active view / Selection) | What the next scan covers. Active view means the elements visible in it; Selection means the selected elements only. |
| **Live** | Keeps the list up to date as you edit, for the scope of the last scan (needs a scan first). Turn it off and the pane stops listening. |
| **Scan** (green) | Runs every rule and built-in check on the scope and fills the list. |
| Filters and Search | Show only some severities, or rows whose text matches. They change what is shown, not what was found. |
| **Locate** (in a row) | Selects the element and shows it: in the current view if it is visible there, otherwise in a plan of its level or a 3D view. |
| **Isolate** | Temporarily isolates the target elements in the active view (Revit's temporary hide/isolate). |
| **Reset** | Ends the temporary isolation. |
| **Color in view** | Colors the target elements in the active view by severity (see below). |
| **Clear colors** | Removes the colors and puts back any overrides the elements had before, for colors made in this Revit session. |
| **Export** | Saves a workbook (.xlsx): a Summary sheet plus one sheet each for Critical, Warning and Info issues. Or, choosing "Scan result for BIM Health Cloud (*.json)", the scan in the engine's ScanResult format, which BIM Health Cloud imports into a model's trend. |

**Target elements** for Isolate and Color in view are the ticked rows, or every row shown when no row
is ticked. So filter to Critical, untick everything, and Color in view colors just the critical ones.

### Color in view

| Color | Severity | RGB |
|---|---|---|
| Red | Critical | 220, 38, 38 |
| Orange | Warning | 245, 158, 11 |
| Teal | Info | 13, 148, 136 |

No severity uses blue, so the colors never look like Revit's blue selection highlight.

An element with several issues gets the color of its **worst** one (Critical over Warning over Info).
The color is applied as Revit's **Override Graphics in View → By Element**: the element's lines and a
solid surface/cut fill take the color. It applies to the **active view only**, and like any By Element
override it **stays** in that view (it is saved with the model) until you press **Clear colors** or
reset the overrides yourself. Switching views does not remove it. Only elements visible in the view
are colored; the status line says how many were.

## Severity: what each level means

Every issue has one of three severities. It is fixed by the rule or check that found it, never
guessed per element.

| Severity | Meaning | Score weight |
|---|---|---|
| **Critical** | The model is wrong or will break a deliverable (a schedule, a tag, a sheet). Fix before issuing. | 1 |
| **Warning** | Likely a problem, or missing data that others need. Fix soon. | 0.5 |
| **Info** | Good practice or a hint to look at; may be fine on purpose. | 0 |

**Scope vs. severity.** A rule's *category* says **which elements it looks at** (for example only
Doors). Its *severity* says **how bad it is when the check fails**. They are independent: two rules
on the same doors can have different severities (Door Mark is Critical, Door Width is Info). A row's
Category column is the element's Revit category, not a severity.

**Instance vs. type.** Some rules read a **type** parameter (target `type`). When a type fails, every
instance of that type is listed, with the tooltip "A type parameter: every instance of the type has
this problem." Fixing the type once fixes them all. Target `instanceOrType` reads the instance first
and falls back to the type, for parameters some families keep on one and some on the other.

## The rules

These come from `DefaultRules/default-rules.json` (version 2.0.0), copied next to the add-in DLL. They
were chosen as common, easy-to-understand data checks for architecture, structure and MEP. They are
**not** taken from a building code or a company standard. The parameter IDs were read from Autodesk's
Snowdon Towers sample models, not guessed.

### Architecture

| Rule | Category | Checks | Reads | Severity |
|---|---|---|---|---|
| ROOM-NAME | Rooms | Name is filled | instance | Warning |
| ROOM-NUMBER | Rooms | Number is filled | instance | Critical |
| ROOM-DEPARTMENT | Rooms | Department is filled | instance | Info |
| ROOM-AREA-MIN | Rooms | Area at least 2 m² (a chosen threshold for slivers and broken rooms) | instance | Warning |
| DOOR-MARK | Doors | Mark is filled | instance | Critical |
| DOOR-TYPE-MARK | Doors | Type Mark is filled | type | Warning |
| DOOR-FIRE-RATING | Doors | Fire Rating is filled | type | Critical |
| DOOR-WIDTH-MIN | Doors | Width at least 815 mm (about 32 in) | type | Info |
| ASSET-CODE-FORMAT | Doors | Asset_Code looks like `DR-0001` (only where the project has an Asset_Code parameter) | instance | Info |
| WINDOW-MARK | Windows | Mark is filled | instance | Warning |
| WINDOW-TYPE-MARK | Windows | Type Mark is filled | type | Warning |

### Structure

| Rule | Category | Checks | Reads | Severity |
|---|---|---|---|---|
| COLUMN-MATERIAL | Structural Columns | Structural Material is set | instance or type | Warning |
| FRAMING-MATERIAL | Structural Framing | Structural Material is set | instance or type | Warning |
| FOUNDATION-MATERIAL | Structural Foundations | Structural Material is set | instance or type | Warning |
| COLUMN-TYPE-MARK | Structural Columns | Type Mark is filled | type | Info |
| FRAMING-TYPE-MARK | Structural Framing | Type Mark is filled | type | Info |

### MEP

| Rule | Category | Checks | Reads | Severity |
|---|---|---|---|---|
| DUCT-SYSTEM | Ducts | System Type is set | instance | Warning |
| PIPE-SYSTEM | Pipes | System Type is set | instance | Warning |
| MECH-EQUIPMENT-MARK | Mechanical Equipment | Mark is filled | instance | Warning |
| PLUMBING-FIXTURE-MARK | Plumbing Fixtures | Mark is filled | instance | Info |
| ELEC-EQUIPMENT-MARK | Electrical Equipment | Mark is filled (panel schedules use it) | instance | Warning |

### Built-in checks

These are not in the rules file; the add-in always runs them.

| Check | Looks at | Severity |
|---|---|---|
| Revit error | Every element Revit lists under an error in Review Warnings | Critical |
| Revit warning | Every element Revit lists under a warning in Review Warnings | Warning |
| Duplicate Mark | Doors, windows, mechanical and electrical equipment sharing a Mark with another element of the same category | Warning |
| Unplaced or not-enclosed room | Rooms with no location, or with no area | Warning |
| Imported CAD | CAD files imported (not linked) into the model | Warning |
| In-place family | Instances of in-place families | Info |
| MEP open end | Ducts and pipes with a connector that is connected to nothing | Warning |
| Not on a circuit | Lighting fixtures, lighting devices and electrical fixtures with an electrical connector that is on no circuit | Warning |

### Limits to know

- **Fire Rating** checks only that a door **type** has a Fire Rating value. It does not check whether
  the rating is right for where the door is (that is code compliance), and it does not check walls.
- **Door Width** reads the family's nominal Width, not the clear opening, so it is only a hint.
- **Not on a circuit** runs only in a model where circuits are designed, that is, when at least one
  element read is on a circuit. In an architectural model with light fixtures but no circuits (they
  are circuited in the electrical model), it would flag every fixture, so it stays quiet there.
- **Open ends** are reported on duct and pipe segments only, not on fittings or equipment.
- Elements in **linked models** are not checked; open the linked model to check it.
- If the element doesn't have the parameter at all, a "is filled / is set" rule reports it (the
  message says the parameter is missing); format and range rules skip that element. That is why
  ASSET-CODE-FORMAT is silent in projects without an Asset_Code parameter.

### Changing the rules

Edit `DefaultRules\default-rules.json` next to the installed DLL and scan again. Each rule has an
`id`, a `category` (a Revit `OST_` name), a `parameter` (`builtIn` and/or `name`, or a shared
parameter `guid`), a `target` (`instance`, `type` or `instanceOrType`), a `check` (`required`,
`regex`, `allowedValues`, or `numericRange` with `min`/`max` and a `unit` such as `mm` or `m2`), a
`severity` (`critical`, `warning`, `info`) and a `message`. Unknown fields are reported and ignored.
A per-project rules file is planned but not connected yet.

## The health score

```
score = 100 × (1 − (critical elements + 0.5 × warning elements) / checked elements)
```

- **Checked elements** are the elements in the scope that some rule or built-in check looks at: the
  rule categories, the duplicate-Mark and built-in categories, plus imports, in-place instances and
  elements named in Revit warnings.
- Each element counts **once**, at its worst severity. A door with three Critical issues counts as one
  critical element. Info issues don't lower the score.
- 100 means no Critical or Warning issue; 0 means every checked element has a Critical issue.
- The pane shows the last 10 whole-model scores of this model as a trend (stored on this computer
  under `%LOCALAPPDATA%\TroyBimTools\ModelHealthChecker\history`).

## Live mode

With **Live** on, Revit tells the add-in which elements changed (added, edited or deleted). After a
short pause (300 ms) the pane updates the list and the score:

- **After a Whole model scan**, it re-checks just the changed elements, plus every instance of a
  changed type, re-reads Revit's warnings and re-checks duplicate Marks.
- **After an Active view scan**, it scans **that view** again, the one you scanned, even if you have
  switched to another view since. Elements that move into or out of the view join or leave the list.
  If the view is deleted, Live says so.
- **After a Selection scan**, it scans again **the elements that were selected when you scanned**.
  Clicking other elements afterwards doesn't change what is checked. Deleted elements drop out; new
  elements you draw are not added (scan again to include them).

Scanning another scope with Live on keeps Live on, now following the new scan.

On the Snowdon Towers architectural sample an edit shows in about half a second. Live updates don't
add points to the score trend; only the scans you run do. Live mode only reads; it never changes the
model.
