using Microsoft.Win32;

namespace ModelHealthChecker.Services;

/// <summary>Questions the pane asks the user; faked in tests and in the unattended in-Revit checks.</summary>
public interface IUserPrompts
{
    /// <summary>Where to save a file; null when the user cancels.</summary>
    string? AskSavePath(string suggestedName, string filter);
}

/// <summary>The real prompts: the Windows save dialog.</summary>
public sealed class RevitUserPrompts : IUserPrompts
{
    public string? AskSavePath(string suggestedName, string filter)
    {
        var dialog = new SaveFileDialog { FileName = suggestedName, Filter = filter, AddExtension = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
