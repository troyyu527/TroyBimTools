namespace ModelHealthChecker.Engine.Models;

/// <summary>
/// Builds the stable key of a parameter: built-in parameters by enum name, shared parameters by GUID,
/// anything else by name. Names change with Revit's language and can repeat; the other two don't.
/// </summary>
public static class ParameterKey
{
    public static string For(string? builtInParameter, Guid? sharedGuid, string name)
    {
        if (!string.IsNullOrEmpty(builtInParameter) && builtInParameter != "INVALID")
        {
            return "BIP:" + builtInParameter;
        }

        if (sharedGuid is { } guid && guid != Guid.Empty)
        {
            return "SP:" + guid.ToString("D");
        }

        return "NAME:" + name;
    }
}
