# Auto-Sheet Generator

A Revit 2025 add-in that creates sheets from a sheet list (Excel or CSV): each with its title block,
number, name and parameters, and the listed views placed on it. Every row is checked in a preview before
anything changes, and the batch is one undoable action; the sheets can then be exported to PDF and DWG.
Part of [Troy BIM Tools](../README.md).

**Status:** in progress.

## Build and load

Requires Revit 2025 and the .NET 8 SDK or newer. Close Revit first (it locks the add-in DLL), then:

```
dotnet build
```

A Debug build also writes a manifest to `%APPDATA%\Autodesk\Revit\Addins\2025\` that points at the
built DLL; `dotnet clean` removes it. Start Revit 2025: the add-in is on the **Troy BIM Tools** tab,
panel **Sheets**. Revit asks once per unsigned add-in whether to load it; choose **Always Load**.
