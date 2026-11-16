using System.IO;
using Autodesk.Revit.DB;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// Pick mode shows selected elements in orange (user, 2026-11-16), so it can't be mistaken for Revit's own
/// selection: Revit's selection colour is switched to orange while Pick runs and back to the user's colour
/// when it ends. The user's colour is written to a file first, so if Revit stops during a pick, the next
/// start of the add-in puts it back (<see cref="RestoreAfterCrash"/>); orange never stays outside Pick.
/// </summary>
public static class PickColor
{
    public static readonly Color Orange = new(255, 128, 0);

    private static readonly string SavedFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TroyBimTools", "SmartAutoDimensioner", "selection-color.txt");

    /// <summary>Runs the pick with the orange selection colour, restoring the user's colour however it ends.</summary>
    public static T While<T>(Func<T> pick)
    {
        ColorOptions options = ColorOptions.GetColorOptions();
        Color saved = options.SelectionColor;
        bool changed = !Same(saved, Orange);
        if (changed)
        {
            Save(saved);
            options.SelectionColor = Orange;
        }

        try
        {
            return pick();
        }
        finally
        {
            if (changed)
            {
                options.SelectionColor = saved;
                Forget();
            }
        }
    }

    /// <summary>At startup: a colour left saved means Revit stopped during a pick, so the user's colour is put back.</summary>
    public static void RestoreAfterCrash()
    {
        try
        {
            if (File.Exists(SavedFile) && File.ReadAllText(SavedFile).Split(',') is [var r, var g, var b]
                && byte.TryParse(r, out byte red) && byte.TryParse(g, out byte green) && byte.TryParse(b, out byte blue))
            {
                ColorOptions options = ColorOptions.GetColorOptions();
                if (Same(options.SelectionColor, Orange))
                {
                    options.SelectionColor = new Color(red, green, blue);
                }
            }

            Forget();
        }
        catch (Exception)
        {
            // a colour that can't be restored must never stop the add-in from loading
        }
    }

    private static bool Same(Color a, Color b) => a.IsValid && a.Red == b.Red && a.Green == b.Green && a.Blue == b.Blue;

    private static void Save(Color color)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SavedFile)!);
        File.WriteAllText(SavedFile, $"{color.Red},{color.Green},{color.Blue}");
    }

    private static void Forget()
    {
        if (File.Exists(SavedFile))
        {
            File.Delete(SavedFile);
        }
    }
}
