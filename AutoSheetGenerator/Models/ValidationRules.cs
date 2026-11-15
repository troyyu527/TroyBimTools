namespace AutoSheetGenerator.Models;

/// <summary>The status of a row in the preview (F3).</summary>
public enum RowStatus
{
    /// <summary>Will be created.</summary>
    Ready,

    /// <summary>The number exists and "update existing" is on: name and parameters will be updated (F7).</summary>
    WillUpdate,

    /// <summary>Created, but with something to know: a view not found or already placed, a default title block.</summary>
    ReadyWithWarnings,

    /// <summary>The same number is on an earlier row of the list.</summary>
    DuplicateInList,

    /// <summary>The number exists in the project and "update existing" is off.</summary>
    NumberExists,

    /// <summary>The number or name contains a character Revit refuses, or the number or name is empty.</summary>
    InvalidCharacters,

    /// <summary>The title block isn't in the project and no default is chosen (F4).</summary>
    TitleBlockNotFound,

    /// <summary>The sheet exists and the row asks for nothing different: nothing to do (a register round trip).</summary>
    Unchanged,
}

/// <summary>A validated row: what will happen, why, and what it resolved to in the project.</summary>
public sealed record ValidatedRow(
    SheetRequest Request,
    RowStatus Status,
    IReadOnlyList<string> Messages,
    TitleBlockInfo? TitleBlock,
    IReadOnlyList<ViewInfo> ViewsToPlace,
    SheetInfo? ExistingSheet)
{
    /// <summary>Whether Start will create or update this row (blocking statuses won't).</summary>
    public bool CanRun => Status is RowStatus.Ready or RowStatus.WillUpdate or RowStatus.ReadyWithWarnings;
}

/// <summary>What the user chose that changes validation: a default title block and "update existing".</summary>
public sealed record ValidationOptions(TitleBlockInfo? DefaultTitleBlock, bool UpdateExisting);

/// <summary>
/// Checks every row of a sheet list against the project before anything changes (F3, N2). Pure, so every
/// status is unit-tested on the Snowdon Towers snapshot. The character rules are the ones Revit 2025 was
/// seen to enforce in Step 1 (S1-4), and sheet numbers are compared ignoring case, as Revit does.
/// </summary>
public static class ValidationRules
{
    /// <summary>Characters Revit refuses in a sheet number (S1-4: the message lists all but ':' and '\').</summary>
    public const string ForbiddenInNumber = "{}[]|;<>?`~:\\";

    /// <summary>Characters Revit refuses in a sheet name: the same as numbers (S2-2 tried each one in Revit 2025).</summary>
    public const string ForbiddenInName = ":{}[]|;<>?`~\\";

    public static IReadOnlyList<ValidatedRow> Validate(IReadOnlyList<SheetRequest> rows, ProjectSnapshot project, ValidationOptions options)
    {
        var existing = project.Sheets.GroupBy(s => s.Number, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var seenNumbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var viewsTaken = new Dictionary<long, string>(); // views placed by earlier rows of this list
        var result = new List<ValidatedRow>();

        foreach (SheetRequest row in rows)
        {
            var messages = new List<string>();
            RowStatus? blocking = null;

            string? badNumber = Bad(row.Number, ForbiddenInNumber);
            string? badName = Bad(row.Name, ForbiddenInName);
            if (row.Number.Length == 0 || row.Name.Length == 0)
            {
                blocking = RowStatus.InvalidCharacters;
                messages.Add(row.Number.Length == 0 ? "No sheet number" : "No sheet name");
            }
            else if (badNumber is not null || badName is not null)
            {
                blocking = RowStatus.InvalidCharacters;
                messages.Add(badNumber is not null ? $"The number can't contain \"{badNumber}\"" : $"The name can't contain \"{badName}\"");
            }

            if (row.Number.Length > 0 && seenNumbers.TryGetValue(row.Number, out int firstRow))
            {
                blocking ??= RowStatus.DuplicateInList;
                messages.Add($"Same number as row {firstRow}");
            }
            else if (row.Number.Length > 0)
            {
                seenNumbers[row.Number] = row.RowNumber;
            }

            existing.TryGetValue(row.Number, out SheetInfo? sheet);
            if (sheet is not null && !options.UpdateExisting)
            {
                blocking ??= RowStatus.NumberExists;
                messages.Add($"Sheet {sheet.Number} \"{sheet.Name}\" exists; tick \"Update existing\" to update it");
            }

            TitleBlockInfo? titleBlock = MatchTitleBlock(row.TitleBlock, project.TitleBlocks);
            bool warned = false;
            if (titleBlock is null && sheet is null)
            {
                if (options.DefaultTitleBlock is null)
                {
                    blocking ??= RowStatus.TitleBlockNotFound;
                    messages.Add(row.TitleBlock.Length == 0 ? "No title block" : $"Title block \"{row.TitleBlock}\" is not in the project");
                }
                else
                {
                    titleBlock = options.DefaultTitleBlock;
                    warned = true;
                    messages.Add($"Title block \"{row.TitleBlock}\" not found; uses the default {options.DefaultTitleBlock.FullName}");
                }
            }

            if (sheet is not null && titleBlock is not null && sheet.TitleBlockTypeId is { } current && current != titleBlock.Id)
            {
                warned = true;
                messages.Add($"Sheet {sheet.Number} keeps its title block; changing an existing sheet's title block isn't done here");
            }

            var views = new List<ViewInfo>();
            foreach (string name in row.Views)
            {
                (ViewInfo? view, string? problem) = MatchView(name, project.Views);
                if (view is null)
                {
                    warned = true;
                    messages.Add(problem!);
                }
                else if (string.Equals(view.PlacedOnSheet, row.Number, StringComparison.OrdinalIgnoreCase))
                {
                    // Already on this very sheet (a register lists each sheet's views): nothing to place, nothing to say.
                }
                else if (view.PlacedOnSheet is not null && !CanBeOnSeveralSheets(view))
                {
                    warned = true;
                    messages.Add($"View \"{view.Name}\" is already on sheet {view.PlacedOnSheet}; not moved");
                }
                else if (viewsTaken.TryGetValue(view.Id, out string? byNumber) && !CanBeOnSeveralSheets(view))
                {
                    warned = true;
                    messages.Add($"View \"{view.Name}\" is placed by sheet {byNumber} earlier in the list");
                }
                else
                {
                    views.Add(view);
                    if (blocking is null)
                    {
                        viewsTaken.TryAdd(view.Id, row.Number);
                    }
                }
            }

            bool unchanged = sheet is not null && !warned && views.Count == 0 && sheet.Name == row.Name
                             && row.Parameters.Where(p => !string.IsNullOrWhiteSpace(p.Value))
                                 .All(p => string.Equals(sheet.Parameters.GetValueOrDefault(p.Key) ?? "", p.Value.Trim(), StringComparison.Ordinal));
            RowStatus status = blocking ?? (unchanged ? RowStatus.Unchanged
                : sheet is not null ? RowStatus.WillUpdate : warned ? RowStatus.ReadyWithWarnings : RowStatus.Ready);
            result.Add(new ValidatedRow(row, status, messages, titleBlock, views, sheet));
        }

        return result;
    }

    /// <summary>"Family : Type" (ignoring case and spaces around the colon), or a type name that only one family has.</summary>
    public static TitleBlockInfo? MatchTitleBlock(string text, IReadOnlyList<TitleBlockInfo> titleBlocks)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        int colon = text.IndexOf(':');
        if (colon > 0)
        {
            string family = text[..colon].Trim(), type = text[(colon + 1)..].Trim();
            return titleBlocks.FirstOrDefault(t => string.Equals(t.FamilyName, family, StringComparison.OrdinalIgnoreCase)
                                                   && string.Equals(t.TypeName, type, StringComparison.OrdinalIgnoreCase));
        }

        var byType = titleBlocks.Where(t => string.Equals(t.TypeName, text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return byType.Count == 1 ? byType[0] : null;
    }

    /// <summary>
    /// A view by name, or "Kind: Name" when several views share the name (e.g. "Floor Plan: Level 1" and
    /// "Ceiling Plan: Level 1"); the kind may be written with or without spaces.
    /// </summary>
    public static (ViewInfo? View, string? Problem) MatchView(string text, IReadOnlyList<ViewInfo> views)
    {
        string name = text.Trim();
        string? kind = null;
        int colon = name.IndexOf(':');
        if (colon > 0)
        {
            string prefix = name[..colon].Replace(" ", "");
            if (views.Any(v => string.Equals(v.ViewType, prefix, StringComparison.OrdinalIgnoreCase)))
            {
                kind = prefix;
                name = name[(colon + 1)..].Trim();
            }
        }

        var found = views.Where(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)
                                     && (kind is null || string.Equals(v.ViewType, kind, StringComparison.OrdinalIgnoreCase))).ToList();
        return found.Count switch
        {
            1 => (found[0], null),
            0 => (null, $"View \"{text.Trim()}\" not found"),
            _ => (null, $"Several views are called \"{name}\" ({string.Join(", ", found.Select(v => v.ViewType).Distinct())}); write it as \"Kind: {name}\""),
        };
    }

    /// <summary>Schedules and legends may appear on many sheets; other views on one only.</summary>
    private static bool CanBeOnSeveralSheets(ViewInfo view) => view.ViewType is "Schedule" or "Legend";

    private static string? Bad(string text, string forbidden) =>
        text.FirstOrDefault(c => forbidden.Contains(c)) is var c && c != default ? c.ToString() : null;
}
