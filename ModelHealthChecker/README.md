# Model Health Checker

A Revit 2025 add-in that checks a model against rules, lists the issues with a health score, and helps
find and fix them. Part of [Troy BIM Tools](../README.md).

**Status:** in progress. The add-in loads with an About button.

## Build and load

Requires Revit 2025 and the .NET 8 SDK or newer. Close Revit first (it locks the add-in DLL), then:

```
dotnet build
```

A Debug build also writes a manifest to `%APPDATA%\Autodesk\Revit\Addins\2025\` that points at the
built DLL; `dotnet clean` removes it. Start Revit 2025: the add-in is on the **Troy BIM Tools** tab.
