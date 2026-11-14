using CommunityToolkit.Mvvm.ComponentModel;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.ViewModels;

/// <summary>One row of the issue grid: the issue, shown as text, and whether the user ticked it.</summary>
public partial class IssueRowViewModel : ObservableObject
{
    public IssueRowViewModel(Issue issue)
    {
        Issue = issue;
    }

    public Issue Issue { get; }

    [ObservableProperty]
    private bool _isChecked;

    public long ElementId => Issue.ElementId;

    public string Category => Issue.Category;

    public string Parameter => Issue.ParameterName ?? "—";

    public string Problem => Issue.Message;

    /// <summary>Shown as the row's tooltip: the detail, and the family and type when known.</summary>
    public string Detail
    {
        get
        {
            string where = Issue.FamilyName is null ? "" : $"\n{Issue.FamilyName} : {Issue.TypeName}";
            string type = Issue.IsTypeParameter ? "\nA type parameter: fixing it changes every instance of the type." : "";
            return $"{Issue.Detail}{where}{type}";
        }
    }

    public Severity Severity => Issue.Severity;

    public string SeverityText => Issue.Severity.ToString();

    /// <summary>True when the row matches the text (id, category, parameter, problem, detail, family, type).</summary>
    public bool Matches(string text) =>
        string.IsNullOrWhiteSpace(text)
        || new[] { ElementId.ToString(), Category, Parameter, Problem, Issue.Detail, Issue.FamilyName, Issue.TypeName, Issue.RuleId }
            .Any(field => field?.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) == true);
}
