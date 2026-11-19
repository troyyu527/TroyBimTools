namespace TroyBimTools.Common.Parameters;

/// <summary>A parameter value as a person sees it: a number (in the display unit) or text; both null means empty.</summary>
public sealed record CellValue(double? Number, string? Text)
{
    public static CellValue Empty { get; } = new(null, null);

    public static CellValue Of(double number) => new(number, null);

    public static CellValue Of(string? text) => new(null, text);
}
