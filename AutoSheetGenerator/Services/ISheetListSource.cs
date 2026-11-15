using AutoSheetGenerator.Models;

namespace AutoSheetGenerator.Services;

/// <summary>Reads a sheet list file; SheetListReader implements it, tests fake it.</summary>
public interface ISheetListSource
{
    SheetTable Read(string path);
}
