namespace ParameterSyncPro.Models;

/// <summary>A model category that has elements, with how many (the category picker's rows).</summary>
public sealed record CategoryInfo(string BuiltInCategory, string Name, int ElementCount);
