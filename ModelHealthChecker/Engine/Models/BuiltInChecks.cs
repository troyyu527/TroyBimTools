namespace ModelHealthChecker.Engine.Models;

/// <summary>
/// The checks every scan makes besides the rules (F2): Revit's own warnings, imported CAD, in-place
/// families, unplaced and not-enclosed rooms. (Duplicate Marks are in RuleEngine, driven by the rule
/// file's category list.) Pure, so they are tested on snapshots.
/// </summary>
public static class BuiltInChecks
{
    public const string RevitWarningId = "BUILTIN-REVIT-WARNING";
    public const string ImportedCadId = "BUILTIN-IMPORTED-CAD";
    public const string InPlaceFamilyId = "BUILTIN-IN-PLACE-FAMILY";
    public const string UnplacedRoomId = "BUILTIN-UNPLACED-ROOM";
    public const string NotEnclosedRoomId = "BUILTIN-NOT-ENCLOSED-ROOM";
    public const string OpenEndId = "BUILTIN-MEP-OPEN-END";
    public const string NotOnCircuitId = "BUILTIN-NOT-ON-CIRCUIT";

    /// <summary>
    /// The categories whose unconnected power connectors are reported. Electrical equipment is left out:
    /// a main switchboard is legitimately fed by no circuit, so it would be a false alarm.
    /// </summary>
    public static readonly IReadOnlyList<string> CircuitCategories = new[] { "OST_ElectricalFixtures", "OST_LightingFixtures", "OST_LightingDevices" };

    private const string RoomAreaKey = "BIP:ROOM_AREA";

    /// <summary>Categories every scan reads because the built-in checks look at them.</summary>
    public static readonly IReadOnlyList<string> AlwaysReadCategories = new[]
    {
        "OST_Rooms", "OST_DuctCurves", "OST_PipeCurves", "OST_ElectricalFixtures", "OST_LightingFixtures", "OST_LightingDevices",
    };

    /// <summary>The parameters the built-in checks read (room area for "not enclosed").</summary>
    public static readonly IReadOnlyList<ParameterRef> NeededParameters = new[] { new ParameterRef("ROOM_AREA", null, null) };

    public static IEnumerable<Issue> Run(IReadOnlyList<ElementFacts> elements, IReadOnlyList<WarningFact> warnings)
    {
        // Circuits are designed only in electrical models: in an architectural model the light fixtures are
        // placeholders with no circuits at all. So "not on a circuit" is only reported when at least one
        // element read is on a circuit (Step 7 finding: 286 false alarms on the architectural sample).
        bool circuitsDesignedHere = elements.Any(e => e.OnCircuit == true);

        foreach (ElementFacts element in elements)
        {
            if (element.ImportKind == "imported")
            {
                yield return Make(ImportedCadId, IssueKind.ImportedCad, Severity.Warning, element,
                    "Imported CAD", "Imported into the model; link it instead so it can be updated and unloaded.");
            }

            if (element.OpenEnds is > 0)
            {
                yield return Make(OpenEndId, IssueKind.OpenEnd, Severity.Warning, element,
                    "Open end", $"{element.OpenEnds} connector(s) connected to nothing: the system doesn't flow through.");
            }

            if (circuitsDesignedHere && element.OnCircuit == false && CircuitCategories.Contains(element.BuiltInCategory))
            {
                yield return Make(NotOnCircuitId, IssueKind.NotOnCircuit, Severity.Warning, element,
                    "Not on a circuit", "Has a power connector but no circuit: panel schedules and loads miss it.");
            }

            if (element.IsInPlace)
            {
                yield return Make(InPlaceFamilyId, IssueKind.InPlaceFamily, Severity.Info, element,
                    "In-place family", "In-place families can't be reused or scheduled reliably; consider a loadable family.");
            }

            if (element.BuiltInCategory == "OST_Rooms")
            {
                if (!element.HasLocation)
                {
                    yield return Make(UnplacedRoomId, IssueKind.UnplacedRoom, Severity.Warning, element,
                        "Unplaced room", "The room exists in schedules but is not placed in any plan.");
                }
                else if (element.Parameters.FirstOrDefault(p => p.Key == RoomAreaKey) is { RawNumber: 0 })
                {
                    yield return Make(NotEnclosedRoomId, IssueKind.NotEnclosedRoom, Severity.Warning, element,
                        "Room not enclosed", "The room is placed but has no area: its bounding walls don't close.");
                }
            }
        }

        foreach (Issue issue in Warnings(warnings))
        {
            yield return issue;
        }
    }

    /// <summary>One issue per element a warning names (each element once per warning text).</summary>
    private static IEnumerable<Issue> Warnings(IReadOnlyList<WarningFact> warnings)
    {
        var seen = new HashSet<(string, long)>();
        foreach (WarningFact warning in warnings)
        {
            Severity severity = warning.Severity == "Warning" ? Severity.Warning : Severity.Critical;
            foreach (ElementRef element in warning.Elements)
            {
                if (seen.Add((warning.Description, element.Id)))
                {
                    yield return new Issue(RevitWarningId, IssueKind.RevitWarning, severity, element.Id, element.UniqueId,
                        element.Category, null, null, null, null, null, null, IsTypeParameter: false, Value: null,
                        warning.Description, $"Revit {warning.Severity.ToLowerInvariant()}.");
                }
            }
        }
    }

    private static Issue Make(string id, IssueKind kind, Severity severity, ElementFacts element, string message, string detail) =>
        new(id, kind, severity, element.Id, element.UniqueId, element.Category, element.FamilyName, element.TypeName,
            element.LevelName, element.TypeId, null, null, IsTypeParameter: false, Value: null, message, detail);
}
