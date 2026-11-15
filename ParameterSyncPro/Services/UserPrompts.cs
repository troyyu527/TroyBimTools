using Microsoft.Win32;

namespace ParameterSyncPro.Services;

/// <summary>The kinds of file the Sync window opens and saves.</summary>
public enum FileKind
{
    /// <summary>An .xlsx workbook (export, import).</summary>
    Workbook,

    /// <summary>A mapping profile .json (F10).</summary>
    Profile,
}

/// <summary>Questions the Sync window asks the user (file dialogs, confirmation); tests and in-Revit checks answer them.</summary>
public interface IUserPrompts
{
    /// <summary>Where to save; null when the user cancels.</summary>
    string? AskSavePath(string suggestedName, FileKind kind);

    /// <summary>Which file to open; null when the user cancels.</summary>
    string? AskOpenPath(FileKind kind);

    /// <summary>A yes/no question before the model changes (N2); true to go ahead.</summary>
    bool Confirm(string question);
}

/// <summary>The real dialogs.</summary>
public sealed class UserPrompts : IUserPrompts
{
    private static (string Filter, string Extension, string? Folder) Of(FileKind kind) => kind == FileKind.Profile
        ? ("Mapping profile (*.json)|*.json", ".json", ProfileStore.DefaultFolder)
        : ("Excel workbook (*.xlsx)|*.xlsx", ".xlsx", null);

    public string? AskSavePath(string suggestedName, FileKind kind)
    {
        var (filter, extension, folder) = Of(kind);
        if (folder is not null)
        {
            System.IO.Directory.CreateDirectory(folder);
        }

        var dialog = new SaveFileDialog { FileName = suggestedName, DefaultExt = extension, Filter = filter, OverwritePrompt = true, InitialDirectory = folder };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? AskOpenPath(FileKind kind)
    {
        var (filter, _, folder) = Of(kind);
        var dialog = new OpenFileDialog { Filter = filter, CheckFileExists = true, InitialDirectory = folder };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public bool Confirm(string question) =>
        System.Windows.MessageBox.Show(question, "Parameter Sync Pro", System.Windows.MessageBoxButton.OKCancel,
            System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.Cancel) == System.Windows.MessageBoxResult.OK;
}
