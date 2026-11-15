# Parameter Sync Pro

A Revit 2025 add-in that exports chosen parameters of chosen categories to Excel, lets someone fill them
in, then imports the workbook back. It shows every difference before it changes anything and applies the
accepted changes as one undoable action. Part of [Troy BIM Tools](../README.md).

**Status:** in progress. The add-in loads with an About button.

## Build and load

Requires Revit 2025 and the .NET 8 SDK or newer. Close Revit first (it locks the add-in DLL), then:

```
dotnet build
```

A Debug build also writes a manifest to `%APPDATA%\Autodesk\Revit\Addins\2025\` that points at the
built DLL; `dotnet clean` removes it. Start Revit 2025: the add-in is on the **Troy BIM Tools** tab.
Revit asks once per unsigned add-in whether to load it; choose **Always Load**.
