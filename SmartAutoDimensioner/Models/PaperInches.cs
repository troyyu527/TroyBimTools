namespace SmartAutoDimensioner.Models;

/// <summary>The offset as the user sets it: paper inches in sixteenths, shown as a fraction (3/8").</summary>
public static class PaperInches
{
    public const double MmPerInch = 25.4;
    public const double Step = 1.0 / 16;
    public const double Min = Step, Max = 1, Default = 3.0 / 8;

    public static double ToMm(double inches) => inches * MmPerInch;

    /// <summary>1/16", 3/8", 1", 1 1/4": rounded to the nearest sixteenth.</summary>
    public static string Format(double inches)
    {
        int sixteenths = (int)Math.Round(inches * 16);
        int whole = sixteenths / 16, rest = sixteenths % 16;
        if (rest == 0)
        {
            return $"{whole}\"";
        }

        int denominator = 16;
        while (rest % 2 == 0)
        {
            rest /= 2;
            denominator /= 2;
        }

        return whole == 0 ? $"{rest}/{denominator}\"" : $"{whole} {rest}/{denominator}\"";
    }
}
