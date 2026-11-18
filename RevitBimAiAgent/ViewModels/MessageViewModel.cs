namespace RevitBimAiAgent.ViewModels;

/// <summary>One line of the chat: who wrote it ("You" or "Agent") and the text.</summary>
public sealed record MessageViewModel(string Author, string Text);
