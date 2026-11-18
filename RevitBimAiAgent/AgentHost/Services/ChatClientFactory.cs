using Microsoft.Extensions.AI;
using OllamaSharp;
using OllamaSharp.Models;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>Creates the chat client for a local Ollama model, with tool calling and a fixed limit on tool rounds.</summary>
public static class ChatClientFactory
{
    /// <summary>Until the evals (Step 8) pick the default.</summary>
    public const string DefaultModel = "qwen3:8b";

    /// <summary>A loop stops after this many rounds of tool calls (runaway calls).</summary>
    public const int MaxToolRounds = 6;

    /// <summary>
    /// The context window asked of Ollama: system prompt, tools, a few code chunks and the conversation fit in
    /// 8K. Ollama's own default for qwen3 (40K) took 10 GB of the 12 GB card for an 8B model (Step 1).
    /// </summary>
    public const int ContextTokens = 8192;

    /// <summary>
    /// Reasoning ("thinking") is off: qwen3 spent 139 tokens (3.6 s) thinking before a one-line tool call and
    /// 18 without (Step 1). The router and code do the reasoning that matters.
    /// </summary>
    public const bool Think = false;

    public static IChatClient Create(string model)
    {
        // Loading a 12–14B model can take a minute on first use, so the timeout is generous.
        HttpClient http = LoopbackHttp.Create(LoopbackHttp.Ollama, TimeSpan.FromMinutes(5));
        IChatClient ollama = new OllamaApiClient(http, model);
        return ollama.AsBuilder()
            .UseFunctionInvocation(configure: invoker =>
            {
                invoker.MaximumIterationsPerRequest = MaxToolRounds;
                invoker.IncludeDetailedErrors = true; // the tool's error text goes back to the model
            })
            .ConfigureOptions(options =>
            {
                options.AddOllamaOption(OllamaOption.NumCtx, ContextTokens);
                options.AddOllamaOption(OllamaOption.Think, Think);
            })
            .Build();
    }
}
