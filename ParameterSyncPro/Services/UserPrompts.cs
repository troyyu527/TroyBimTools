using Microsoft.Win32;

namespace ParameterSyncPro.Services;

/// <summary>Questions the Sync window asks the user (file dialogs); tests and in-Revit checks answer them.</summary>
public interface IUserPrompts
{
    /// <summary>Where to save; null when the user cancels.</summary>
    string? AskSavePath(string suggestedName);

    /// <summary>Which workbook to import; null when the user cancels.</summary>
    string? AskOpenPath();

    /// <summary>A yes/no question before the model changes (N2); true to go ahead.</summary>
    bool Confirm(string question);
}

/// <summary>The real dialogs.</summary>
public sealed class UserPrompts : IUserPrompts
{
    private const string Filter = "Excel workbook (*.xlsx)|*.xlsx";

    public string? AskSavePath(string suggestedName)
    {
        var dialog = new SaveFileDialog { FileName = suggestedName, DefaultExt = ".xlsx", Filter = Filter, OverwritePrompt = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? AskOpenPath()
    {
        var dialog = new OpenFileDialog { Filter = Filter, CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public bool Confirm(string question) =>
        System.Windows.MessageBox.Show(question, "Parameter Sync Pro", System.Windows.MessageBoxButton.OKCancel,
            System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.Cancel) == System.Windows.MessageBoxResult.OK;
}
