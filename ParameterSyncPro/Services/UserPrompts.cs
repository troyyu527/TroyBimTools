using Microsoft.Win32;

namespace ParameterSyncPro.Services;

/// <summary>Questions the Sync window asks the user (file dialogs); tests and in-Revit checks answer them.</summary>
public interface IUserPrompts
{
    /// <summary>Where to save; null when the user cancels.</summary>
    string? AskSavePath(string suggestedName);
}

/// <summary>The real dialogs.</summary>
public sealed class UserPrompts : IUserPrompts
{
    public string? AskSavePath(string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            FileName = suggestedName,
            DefaultExt = ".xlsx",
            Filter = "Excel workbook (*.xlsx)|*.xlsx",
            OverwritePrompt = true,
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
