using Autodesk.Revit.ApplicationServices;

namespace TroyBimTools.Common;

/// <summary>
/// Lines in Revit's own journal (%LOCALAPPDATA%\Autodesk\Revit\&lt;version&gt;\Journals\journal.NNNN.txt), the
/// session record Autodesk support and BIM managers read. Each line names the add-in, so the add-in's steps
/// can be matched to what Revit did around them; the details stay in the add-in's own log (FileLog).
/// Call it in an API context (a command, an ExternalEvent handler, an application event).
/// </summary>
public static class RevitJournal
{
    public static void Comment(Application app, string product, string text) =>
        Write(message => app.WriteJournalComment(message, true), product, text);

    public static void Comment(ControlledApplication app, string product, string text) =>
        Write(message => app.WriteJournalComment(message, true), product, text);

    internal static string Line(string product, string text) => $"{BrandInfo.AppDataFolderName} {product}: {text}";

    private static void Write(Action<string> write, string product, string text)
    {
        try
        {
            write(Line(product, text));
        }
        catch (Exception)
        {
            // the journal is a courtesy: never let it break the add-in
        }
    }
}
