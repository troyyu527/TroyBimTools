# Auto-Sheet Generator

A Revit 2025 add-in that creates sheets from a sheet list (Excel or CSV): each with its title block,
number, name and parameters, with the listed views placed on it. Every row is checked in a preview
**before anything changes**; the batch can be undone; the sheets can then be exported to PDF and DWG.
Part of [Troy BIM Tools](../README.md).

![A 108-row sheet list validated against the project before any sheet is made](docs/sheet-list.png)

## Build and load

Requires Revit 2025 and the .NET 8 SDK or newer. Close Revit first (it locks the add-in DLL), then:

```
dotnet build
```

A Debug build also writes a manifest to `%APPDATA%\Autodesk\Revit\Addins\2025\` that points at the
built DLL; `dotnet clean` removes it. Start Revit 2025 and open a model: the add-in is on the
**Troy BIM Tools** tab, panel **Sheets**. Revit asks once per unsigned add-in whether to load it;
choose **Always Load**.

## How it works

A project's sheets are usually planned in a **drawing register** (a sheet index): a spreadsheet with every
sheet's number, name and title block, kept by the project lead. The add-in turns that register into
sheets — and can write the model's own register for you to start from.

```
 ① Get a list                         ② Check                      ③ Create                  ④ Export
 ─────────────                        ────────                     ─────────                 ────────
 Start from this model ─▶ Excel ─┐
   (the model's sheets)   edit,  │
                          add    ├──▶ every row checked  ──▶ Start batch    ──▶ PDF / DWG
 Blank template ────────▶ rows ──┤     against the model       generation:
 Your own .xlsx / .csv ──────────┘     (nothing changes        new rows create,
                                        yet); untick rows      edited rows update,
                                                               unchanged rows skip
```

**First time on a model:** Auto Sheets → **Start from this model…** → save the Excel file. It lists every
sheet with its title block, views, Drawn By and Checked By, then a few green blank rows. In Excel, rename
sheets or fill the blank rows with new sheets; save; back in the window, **Browse…** to load it. The
preview shows **Unchanged** for sheets you left alone, **Will update** for the ones you edited and
**Ready** for new ones. **Start batch generation** does exactly that.

**Blank template…** writes an empty list with the right headers and three example rows, and a second
worksheet listing the model's title blocks and the views not yet on a sheet, to copy from.

## The sheet list

An `.xlsx` (first worksheet) or `.csv` (comma or semicolon) with a header row. Titles or notes above the
table are fine: the header row is the first one that names the columns below.

| Column | Required | Example |
|---|---|---|
| Sheet Number | yes | `A-101` |
| Sheet Name | yes | `First Floor Plan` |
| Title Block | yes | `D 22 x 34 Horizontal : D 22 x 34 Horizontal` ("Family : Type"), or just the type name if only one family has it |
| Views | no | `Floor Plan: L1; L1 Wall Top` (several separated by `;`) |
| Any other column | no | `Drawn By`, `Checked By`, `Designed By`, `Approved By`, `Issue Date` go to the built-in sheet parameters; any other header is matched to a sheet parameter of that name |

When several views share a name (Snowdon Towers has four called "L1"), write the kind in front:
`Floor Plan: L1`, `Ceiling Plan: L1`. Empty cells leave a parameter as it is.

## Using it

**Troy BIM Tools → Auto Sheets** opens a window that stays open while you work in Revit.

1. **Browse…** picks the list. The columns are guessed from the headers; change them in **Column mapping**.
2. The **Live preview** shows every row with its status (below). Hover the status for the reason, filter
   by status, untick rows to leave them out. Any change of mapping or options checks every row again.
3. Select a row to see its sheet below the list: Revit's **live view** if the sheet exists, or a **sketch**
   of the title block and where the views will go if it doesn't yet.
4. **Global values** (Project Number, Name, Client, Issue Date) are filled in from the model; tick
   "Write these to Project Information" to change them (written once, not per sheet).
5. **Start batch generation** makes the ticked sheets. The log shows what failed and where the time went.
6. **Export…** writes PDF and/or DWG of the list's sheets that are in the model.

### Statuses

| Status | Meaning | Made? |
|---|---|---|
| **Ready** | New number, title block found | Yes |
| **Will update** | The number exists and "Update sheets whose number exists" is on: its name and parameters are updated | Yes |
| **Ready (warnings)** | Made, with something to know: a view not found, ambiguous or already on a sheet (it isn't moved), or the default title block used | Yes |
| **Duplicate in list** | An earlier row has the same number | No |
| **Number exists** | The number is in the project and "update" is off | No |
| **Invalid characters** | The number or name contains a character Revit refuses — `{ } [ ] \| ; < > ? ` ~ : \` — or is empty | No |
| **Title block not found** | Not in the project, and no default title block is chosen | No |
| **Unchanged** | The sheet exists and the row asks for nothing different (a register row left as it was) | Nothing to do |

Numbers are compared ignoring case, as Revit does ("a101" is A101).

### Running the batch

- Each sheet is made in its own sub-transaction: a sheet that fails rolls back alone and **never leaves a
  half-made sheet**. The number is checked again just before each sheet is made.
- **Run** option:

  | Option | Undo | Progress and Cancel |
  |---|---|---|
  | **Automatic** (default) | One Undo when the list places fewer than 15 views | When it places 15 or more: runs in groups of 10 |
  | All at once | One Undo | None while it runs |
  | In groups of 10 | One Undo per group | Progress bar; Cancel stops between groups (groups done stay) |

  Revit can't keep one undoable action open while it redraws the window, so progress and Cancel mean
  one Undo per group.

### Views

Listed views are placed in the middle of the title block's **drawing area**: the title block's outline
less a title strip (15% of the width on the right of a landscape sheet, of the height at the bottom of a
portrait one) and a small margin. Several views on one sheet share it in equal columns. Schedules are
placed too. A view already on another sheet is reported and not moved; a view larger than its space is
placed and reported, so you can change its scale.

### Export

- File names follow a rule, by default `{Number}-{Name}`; `{Revision}` is the sheet's current revision.
  Characters Windows forbids become `_`; duplicate names get ` (2)`, ` (3)`…
- PDF: one file per sheet, or one combined PDF. DWG: with the project's first DWG export setup, or
  Revit's defaults.
- Revit allows exporting only with a license. In Revit's free **Viewer mode** (the title bar says
  "VIEWER MODE") Revit refuses to export; the add-in stops at the first refusal and says so ("Revit
  refused to export: … In Revit's Viewer mode exporting needs a license"). Revit's API has no way to ask
  beforehand, so the button stays enabled.

## Speed (Snowdon Towers architectural sample)

| Action | Time |
|---|---|
| Read the project (9 title blocks, 55 sheets, 302 views) | 0.1–0.3 s |
| Load and check a 108-row list | 1.6–2.3 s |
| Make 200 sheets with a title block and two parameters | 2.9–4.4 s |
| Place a view | about 1.7 s each (Revit drawing the view into its viewport) |

## Limits

- Revit 2025 only. The add-in doesn't create views, revisions or title block families.
- A title block's drawing area isn't available from Revit, so the 15% title strip is a fixed rule.
- Views keep their own scale; fitting a view to its sheet is left to the user.
