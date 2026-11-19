namespace RevitBimAiAgent.ViewModels;

/// <summary>One line of the trace panel: the route, a tool call with its arguments, or its result and duration.</summary>
/// <param name="Title">"Route: Read", "find_elements", "find_elements: 12 ms".</param>
/// <param name="Detail">The tools offered, the call's arguments, or the result (shortened).</param>
/// <param name="Failed">The call failed or its arguments were invalid.</param>
public sealed record TraceItemViewModel(string Title, string? Detail, bool Failed = false);
