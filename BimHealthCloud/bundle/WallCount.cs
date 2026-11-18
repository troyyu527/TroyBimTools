using System.Text.Json;

namespace BimHealthCloud.Bundle;

/// <summary>The spike's output file (count.json): how many walls the model has, and which Revit counted them.</summary>
public static class WallCount
{
    public const string FileName = "count.json";

    public static string ToJson(int walls, string revitVersion, string revitBuild) =>
        JsonSerializer.Serialize(new { walls, revitVersion, revitBuild });
}
