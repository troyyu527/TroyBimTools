using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>
/// One numeric code limit. <see cref="Quote"/> is the words of the cited chunk that state it (a test reads the chunk);
/// a limit from a standard the index doesn't hold has <see cref="Indexed"/> false and says so in <see cref="Note"/>.
/// </summary>
/// <param name="LimitMm">The limit in millimetres, from the inches the code states (25.4 mm each).</param>
/// <param name="IsMaximum">A maximum (value ≤ limit passes) or a minimum (value ≥ limit passes).</param>
/// <param name="Source">The PDF the chunk comes from.</param>
public sealed record CodeRule(string Id, string What, double LimitMm, bool IsMaximum, string Code, string Provision, int Page, string ChunkId, string Source, string Quote,
    bool Indexed = true, string? Note = null)
{
    /// <summary>"2022 NYC Building Code §1011.5.2, p. 33".</summary>
    public string Cite => Indexed ? $"{Code} §{Provision}, p. {Page}" : $"{Code} §{Provision} ({CodeRules.NotIndexed})";

    /// <summary>"7 in (177.8 mm) max".</summary>
    public string LimitText => $"{Length.Show(LimitMm)} {(IsMaximum ? "max" : "min")}";

    public bool Passes(double valueMm) => IsMaximum ? valueMm <= LimitMm + Tolerance : valueMm >= LimitMm - Tolerance;

    /// <summary>Revit's lengths are rounded; a value within this of the limit is at it.</summary>
    public const double Tolerance = 0.05;

    /// <summary>A rule from a standard the index doesn't hold: the indexed section that requires the standard (NYC BC §1101.2).</summary>
    public CodeChunk? BasisChunk() => Indexed ? null
        : new(ChunkId, "New York City", "2022 NYC Building Code", "", "", "", ["1101.2"], 1, 1, Source, "",
            "2022 NYC Building Code §1101.2, p. 1\n\n1101.2 Design. Buildings and facilities shall be designed and constructed to be accessible in accordance with ICC A117.1 and this code.");

    /// <summary>The chip for this rule's chunk (or, not indexed, its label).</summary>
    public CodeChunk AsChunk() => new(ChunkId, "New York City", Code, "", "", "", [Provision], Page, Page, Source, "",
        Indexed ? $"{Cite}\n\n… {Quote} … (search_code \"{Provision}\" shows the whole section)" : $"{Cite}\n\n{Quote}. {Note}");
}

/// <summary>The limits the checks use, each copied from an indexed chunk with its citation (Step 6). Pure.</summary>
public static class CodeRules
{
    public const string NotIndexed = "referenced standard, not indexed — value from the rule file";

    private const string Bc = "2022 NYC Building Code";

    private const string Egress = "2022BC_Chapter10_EgressWBwm.pdf";

    private const string Accessibility = "2022BC_Chapter11_AccessibilityWBwm.pdf";

    public static readonly CodeRule RiserMax = new("stair-riser-max", "Riser height", 7 * 25.4, true, Bc, "1011.5.2", 33, "S022#080", Egress, "Stair riser heights shall be 7 inches (177.8 mm) maximum");
    public static readonly CodeRule RiserMin = new("stair-riser-min", "Riser height", 4 * 25.4, false, Bc, "1011.5.2", 33, "S022#080", Egress, "4 inches (101.6 mm) minimum");
    public static readonly CodeRule TreadMin = new("stair-tread-min", "Tread depth", 11 * 25.4, false, Bc, "1011.5.2", 33, "S022#080", Egress, "Rectangular tread depths shall be 11 inches (279.4 mm) minimum");
    public static readonly CodeRule StairWidthMin = new("stair-width-min", "Stair width", 44 * 25.4, false, Bc, "1011.2", 33, "S022#077", Egress, "the minimum width shall be not less than 44 inches");

    // The code's own metric figure for 32 in is a misprint (812.2 mm); 32 × 25.4 = 812.8 mm
    public static readonly CodeRule DoorClearWidthMin = new("door-clear-width-min", "Door clear width", 32 * 25.4, false, Bc, "1010.1.1.1", 21, "S022#051", Egress, "minimum clear width of 32 inches");

    // Step 7 (Q7.1): NYC BC §1101.2 (indexed, S023#001) requires ICC A117.1, which the index doesn't hold; these values
    // are from the rule file and are labeled so wherever they are cited.
    private const string A117 = "ICC A117.1-2017";

    public const string A117Basis = "Required by 2022 NYC Building Code §1101.2, p. 1 (\"accessible in accordance with ICC A117.1\"); ICC A117.1 itself isn't in the index.";

    public static readonly CodeRule TurningSpace = new("turning-space", "Turning circle", 60 * 25.4, false, A117, "304.3.1", 0, "S023#001", Accessibility,
        "a circular turning space of 60 inches (1525 mm) minimum diameter", Indexed: false, Note: A117Basis);

    public static readonly CodeRule DoorPullDepth = new("door-pull-depth", "Pull-side clear depth", 60 * 25.4, false, A117, "404.2.4.1", 0, "S023#001", Accessibility,
        "front approach, pull side: 60 inches (1525 mm) minimum perpendicular to the doorway", Indexed: false, Note: A117Basis);

    public static readonly CodeRule DoorLatchClearance = new("door-latch-clearance", "Latch-side clearance", 18 * 25.4, false, A117, "404.2.4.1", 0, "S023#001", Accessibility,
        "front approach, pull side: 18 inches (455 mm) minimum beyond the latch side of the door", Indexed: false, Note: A117Basis);

    public static IReadOnlyList<CodeRule> All { get; } = [RiserMax, RiserMin, TreadMin, StairWidthMin, DoorClearWidthMin, TurningSpace, DoorPullDepth, DoorLatchClearance];

    public static IReadOnlyList<CodeRule> Stairs { get; } = [RiserMax, RiserMin, TreadMin, StairWidthMin];
}

/// <summary>Lengths as the checks show them: inches first (the code's unit), millimetres after.</summary>
public static class Length
{
    /// <summary>"7 in (177.8 mm)", "7.5 in (190.5 mm)".</summary>
    public static string Show(double mm) => $"{Math.Round(mm / 25.4, 2):0.##} in ({mm:0.#} mm)";
}

/// <summary>One rule applied to one element.</summary>
public sealed record RuleResult(string Rule, string What, string Value, string Limit, bool Pass, string Cite);

/// <summary>One element's result: fail when any rule fails; Note says what the facts can't show.</summary>
public sealed record ElementCheck(long Id, string Name, string? Level, bool Pass, IReadOnlyList<RuleResult> Results, string? Note = null);

/// <summary>What check_stairs and check_doors return. <see cref="Summary"/> is written by code and is the answer's backbone.</summary>
public sealed record CheckReport(string Check, string Scope, int Checked, int Passed, int Failed, IReadOnlyList<long> FailingIds, IReadOnlyList<ElementCheck> Elements,
    IReadOnlyList<string> Citations, string Summary, string Next)
{
    public const string NextText =
        "Tell the user the result as given (pass or fail is decided here, not by you), with each failing value, its limit and its citation. " +
        "They can say \"select failing\" to select the failing elements.";
}

/// <summary>Stair and door checks against <see cref="CodeRules"/>. Pure.</summary>
public static class CodeChecks
{
    public static CheckReport Stairs(string scope, IReadOnlyList<StairFact> stairs)
    {
        var elements = new List<ElementCheck>();
        foreach (StairFact s in stairs)
        {
            var results = new List<RuleResult>
            {
                Apply(CodeRules.RiserMax, s.RiserMm),
                Apply(CodeRules.RiserMin, s.RiserMm),
                Apply(CodeRules.TreadMin, s.TreadMm),
            };
            if (s.WidthMm is { } width)
            {
                results.Add(Apply(CodeRules.StairWidthMin, width));
            }

            elements.Add(new ElementCheck(s.Id, Label("Stair", s.Mark, s.Id), s.BaseLevel, results.All(r => r.Pass), results,
                s.WidthMm is null ? "Width not read (no run)." : "Width is the narrowest run's; exceptions (e.g. 36 in for small occupant loads) aren't considered."));
        }

        return Report("stairs", scope, elements, CodeRules.Stairs);
    }

    public static CheckReport Doors(string scope, IReadOnlyList<DoorFact> doors)
    {
        var elements = new List<ElementCheck>();
        foreach (DoorFact d in doors)
        {
            if (d.WidthMm is not { } width)
            {
                elements.Add(new ElementCheck(d.Id, Label("Door", d.Mark, d.Id), d.Level, true, [], "No width parameter; not checked."));
                continue;
            }

            RuleResult result = Apply(CodeRules.DoorClearWidthMin, width);
            elements.Add(new ElementCheck(d.Id, Label("Door", d.Mark, d.Id), d.Level, result.Pass, [result with { What = "Nominal width" }],
                result.Pass ? "Nominal leaf width; the clear opening is smaller (frame and stops), so confirm it on site or in the family." : null));
        }

        return Report("doors", scope, elements, [CodeRules.DoorClearWidthMin]);
    }

    private static RuleResult Apply(CodeRule rule, double valueMm) =>
        new(rule.Id, rule.What, Length.Show(valueMm), rule.LimitText, rule.Passes(valueMm), rule.Cite);

    private static string Label(string kind, string? mark, long id) => string.IsNullOrWhiteSpace(mark) ? $"{kind} {id}" : $"{kind} {mark}";

    private static CheckReport Report(string check, string scope, List<ElementCheck> elements, IReadOnlyList<CodeRule> rules)
    {
        List<ElementCheck> failing = elements.Where(e => !e.Pass).ToList();
        string summary = elements.Count == 0
            ? $"No {check} in {scope}."
            : $"{elements.Count} {Plural(check, elements.Count)} checked in {scope}: {elements.Count - failing.Count} pass, {failing.Count} fail."
              + string.Concat(failing.Select(f => " " + f.Name + " fails: " + string.Join("; ", f.Results.Where(r => !r.Pass).Select(r => $"{r.What.ToLowerInvariant()} {r.Value}, limit {r.Limit} ({r.Cite})")) + "."));
        return new CheckReport(check, scope, elements.Count, elements.Count - failing.Count, failing.Count, failing.Select(f => f.Id).ToList(), elements,
            rules.Select(r => r.Cite).Distinct().ToList(), summary, CheckReport.NextText);
    }

    private static string Plural(string check, int count) => count == 1 ? check.TrimEnd('s') : check;

    /// <summary>Turning space per room (Step 7) as a report; values from ICC A117.1, labeled not indexed.</summary>
    public static CheckReport TurningSpace(string scope, IReadOnlyList<TurningSpaceResult> rooms)
    {
        CodeRule rule = CodeRules.TurningSpace;
        List<ElementCheck> elements = rooms.Select(r => new ElementCheck(r.RoomId, r.Room, r.Level, r.Pass,
            [new RuleResult(rule.Id, rule.What, r.LargestDiameterMm > 0 ? $"largest circle {Length.Show(r.LargestDiameterMm)}" : "no free floor", rule.LimitText, r.Pass, rule.Cite)],
            r.Note)).ToList();
        return WithBasis(Report("rooms", scope, elements, [rule]));
    }

    /// <summary>Pull-side clearance per door (Step 7) as a report.</summary>
    public static CheckReport DoorClearance(string scope, IReadOnlyList<DoorClearanceResult> doors)
    {
        CodeRule depth = CodeRules.DoorPullDepth;
        List<ElementCheck> elements = doors.Select(d => new ElementCheck(d.DoorId, d.Door, d.Level, d.Pass,
            [new RuleResult(depth.Id, "Pull-side clear floor space", d.Detail.Replace("Not clear: ", "", StringComparison.Ordinal).Replace("Clear: ", "", StringComparison.Ordinal).TrimEnd('.'),
                $"{CodeRules.DoorLatchClearance.LimitText} beyond the latch, {depth.LimitText} deep", d.Pass, depth.Cite)],
            d.Room is null ? "Not checked: no room on its pull side." : null)).ToList();
        return WithBasis(Report("doors", scope, elements, [depth]));
    }

    private static CheckReport WithBasis(CheckReport report) =>
        report with { Summary = report.Summary + " Values from ICC A117.1 (required by 2022 NYC Building Code §1101.2, p. 1; the standard isn't in the index)." };
}
