# Parameter Sync Pro

A Revit 2025 add-in that exports chosen parameters of chosen categories to Excel, lets someone fill them
in (a PM, procurement, a consultant), then imports the workbook back. It shows **every difference
before anything changes**, and applies only the changes you tick, as **one undoable action**. No Excel
installation is needed. Part of [Troy BIM Tools](../README.md).

![The import preview: every difference listed before anything changes in Revit](docs/import-preview.png)

## Build and load

Requires Revit 2025 and the .NET 8 SDK or newer. Close Revit first (it locks the add-in DLL), then:

```
dotnet build
```

A Debug build also writes a manifest to `%APPDATA%\Autodesk\Revit\Addins\2025\` that points at the
built DLL; `dotnet clean` removes it. Start Revit 2025 and open a model: the add-in is on the
**Troy BIM Tools** tab, panel **Parameter Sync**. Revit asks once per unsigned add-in whether to load
it; choose **Always Load**.

## Using it

**Troy BIM Tools → Parameter Sync** opens a window that stays open while you work in Revit.

### 1 · Choose and export

1. **Load categories** lists the model's categories that have elements, with their counts.
2. Select a category to see its parameters: **instance** parameters and **type** parameters are listed
   separately, with their kind and unit. Greyed ones are read-only. Hover a name to see which Revit
   parameter it is (some names appear twice, for example two "Height" parameters).
3. Tick the parameters you want. Ticking one also ticks its category.
4. The **Data mapping** list shows every ticked parameter and its Excel column. Type a name to rename a
   column; leave it empty to use the parameter's name.
5. **Export to Excel…** writes one worksheet per category. **Cancel** stops between categories.

### The workbook

| Column | What it is |
|---|---|
| UniqueId, ElementId, Family, Type | Which element the row is. Grey and locked: the import finds elements by UniqueId |
| One column per parameter | The values. Grey and locked if the parameter is read-only |

- **Units:** numbers are written as plain numbers in the project's units, with the unit in the header,
  e.g. `Width [Feet]`. "Feet and fractional inches" is written as decimal feet so the cell stays a number.
- **Yes/No** parameters have a Yes/No dropdown.
- **Type parameters** are marked `(type)`: every row of a type shows the type's value.
- A hidden second row holds each column's parameter ID, so you may rename headers, move columns, delete
  rows you don't need and add columns of your own (those are ignored on import).
- That row ends with a **signature** of its IDs. If the row is edited, or a parameter column is removed,
  the import refuses the sheet ("the hidden id row was changed after the export") instead of putting values
  into the wrong parameter. Export again to get a fresh sheet.
- Only workbooks exported by Parameter Sync Pro can be imported: one row per element, one column per
  parameter. A hand-made or transposed sheet has no ID row and is skipped with a message.
- The sheet is protected **without a password**, to prevent accidental edits of the key columns.

### 2 · Import, preview and sync

**Import workbook…** reads the workbook and compares it with the model. **Nothing changes yet.** Each
row of the preview has a status:

| Status | Meaning | Applied? |
|---|---|---|
| **OK** | The workbook's value equals the model's (hidden unless "Show unchanged") | — |
| **Update** | A valid new value | Yes, if ticked (ticked by default) |
| **Invalid value** | The text can't be used: e.g. text in a number column, an empty number, "maybe" for Yes/No, or the project's unit changed since the export | No |
| **Read-only** | The value was changed, but the parameter can't be written | No |
| **Not found** | No element with this UniqueId (deleted since the export), or the element lacks the parameter | No |
| **Type conflict** | Rows of the same type ask for different values of a type parameter | No: edit the rows to agree |
| **Duplicate row** | The same element (UniqueId) is on more than one row, e.g. a copied row | No: keep one row |

- A **type parameter** shows once per type, with how many instances it affects; all its rows must agree.
- Numbers typed as text use your Windows number format (in German settings "2,5" is 2.5).
- An empty cell where the model has no value either is OK. Revit can't clear a number, so an empty cell
  where the model has a number is Invalid.

**Execute sync…** asks for confirmation, then applies the ticked updates. Then:

- **One Undo** in Revit (**Parameter Sync**) reverts the whole sync.
- If one element's value is refused, only that element is rolled back; the log lists it with the reason.
- If a value was **changed in Revit after the import** (it no longer matches the preview's "Revit value"),
  it is not overwritten: the element is skipped and listed as "changed in Revit since the preview".
  Import again to see the new state.
- Elements borrowed by someone else in a workshared model are skipped and listed.
- Revit warnings caused by the change (e.g. a duplicate Mark) are counted in the log instead of opening a
  dialog.
- The preview is cleared afterwards; import the workbook again to compare.

The tool never creates or deletes elements, and never writes Family, Type, Level or other element
references (they are exported for reference only).

### Profiles

A profile is **not** a workbook and holds no values: it only remembers your export choices.
**Save profile…** stores the ticked categories, parameters and column names as a `.json` file (default
folder `%APPDATA%\TroyBimTools\ParameterSyncPro\profiles`; you can save it anywhere, e.g. a shared
drive). **Load profile…** ticks them again in any model; parameters that model doesn't have are listed
in the log.

### Log

Every export, import, sync and profile action is listed at the bottom of the window and in
`%LOCALAPPDATA%\TroyBimTools\ParameterSyncPro\logs\`.

## Speed (Snowdon Towers architectural sample)

| Action | Time |
|---|---|
| Export 1,438 elements × 10 parameters (Doors, Walls, Furniture) | 2.4 s |
| Write 10,000 rows × 10 parameters (workbook only) | about 1 s |
| Sync a new Mark on all 142 doors | 0.8 s |
| Sync 19 Marks and one door type's Fire Rating (14 doors) | 6.8 s, almost all Revit regenerating |

## Limits

- Revit 2025 only.
- Parameters are matched by built-in ID or shared-parameter GUID; project and family parameters
  without either are matched by name.
- Element-reference values (Family, Level, Phase…) are read-only here.
- Shared parameters that the project doesn't have are not added.
