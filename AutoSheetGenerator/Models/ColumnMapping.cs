namespace AutoSheetGenerator.Models;

/// <summary>
/// Which column of the list holds what (F2): Sheet Number, Sheet Name and Title Block are required; Views
/// is optional ("Level 1; Level 2"); every other mapped column is a sheet parameter, by key.
/// Column indexes are 0-based; -1 means not mapped.
/// </summary>
public sealed record ColumnMapping(int Number, int Name, int TitleBlock, int Views, IReadOnlyDictionary<int, string> Parameters)
{
    /// <summary>Sheet parameters Revit has built in, by the header texts people usually give them.</summary>
    public static readonly IReadOnlyDictionary<string, string> KnownSheetParameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Drawn By"] = "BIP:SHEET_DRAWN_BY",
        ["Checked By"] = "BIP:SHEET_CHECKED_BY",
        ["Designed By"] = "BIP:SHEET_DESIGNED_BY",
        ["Approved By"] = "BIP:SHEET_APPROVED_BY",
        ["Sheet Issue Date"] = "BIP:SHEET_ISSUE_DATE",
        ["Issue Date"] = "BIP:SHEET_ISSUE_DATE",
    };

    private static readonly string[] NumberHeaders = { "Sheet Number", "Number", "Sheet No", "Sheet No.", "No." };
    private static readonly string[] NameHeaders = { "Sheet Name", "Name", "Title" };
    private static readonly string[] TitleBlockHeaders = { "Title Block", "TitleBlock", "Title Block Type", "TitleBlock Type", "Assigned Title Block" };
    private static readonly string[] ViewHeaders = { "Views", "View", "Views to Place", "View Names" };

    public bool IsComplete => Number >= 0 && Name >= 0 && TitleBlock >= 0;

    /// <summary>
    /// A first guess from the headers: the usual names for the required columns and Views; known sheet
    /// parameters by name; any other non-empty header becomes a parameter matched by name ("NAME:Discipline").
    /// </summary>
    public static ColumnMapping Guess(IReadOnlyList<string> headers)
    {
        int Find(string[] names) => headers.ToList().FindIndex(h => names.Any(n => string.Equals(h.Trim(), n, StringComparison.OrdinalIgnoreCase)));

        int number = Find(NumberHeaders), name = Find(NameHeaders), titleBlock = Find(TitleBlockHeaders), views = Find(ViewHeaders);
        var parameters = new Dictionary<int, string>();
        for (int i = 0; i < headers.Count; i++)
        {
            string header = headers[i].Trim();
            if (i == number || i == name || i == titleBlock || i == views || header.Length == 0)
            {
                continue;
            }

            parameters[i] = KnownSheetParameters.TryGetValue(header, out string? key) ? key : "NAME:" + header;
        }

        return new ColumnMapping(number, name, titleBlock, views, parameters);
    }

    /// <summary>The list's rows as sheet requests; rows with no number, name and title block are skipped as blank.</summary>
    public IReadOnlyList<SheetRequest> Apply(SheetTable table) =>
        table.Rows
            .Select(r => new SheetRequest(r.RowNumber, r.Cell(Number), r.Cell(Name), r.Cell(TitleBlock),
                Views < 0 ? Array.Empty<string>() : SplitViews(r.Cell(Views)),
                Parameters.ToDictionary(p => p.Value, p => r.Cell(p.Key))))
            .Where(r => r.Number.Length > 0 || r.Name.Length > 0 || r.TitleBlock.Length > 0)
            .ToList();

    /// <summary>"Level 1; Level 2" or one view per line → the view names.</summary>
    public static IReadOnlyList<string> SplitViews(string cell) =>
        cell.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>One sheet the list asks for (before validation).</summary>
public sealed record SheetRequest(
    int RowNumber,
    string Number,
    string Name,
    string TitleBlock,
    IReadOnlyList<string> Views,
    IReadOnlyDictionary<string, string> Parameters);
