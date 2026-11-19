using OllamaSharp;
using OllamaSharp.Models;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>The models installed in the local Ollama (never pulled), and loading one before the first question.</summary>
public sealed class OllamaModels : IModelStore, IDisposable
{
    private readonly OllamaApiClient _ollama = new(LoopbackHttp.Create(LoopbackHttp.Ollama, TimeSpan.FromMinutes(5)));

    /// <summary>Installed chat models by name; embedding-only models are left out.</summary>
    public async Task<string[]> InstalledAsync(CancellationToken cancellationToken)
    {
        IEnumerable<Model> models = await _ollama.ListLocalModelsAsync(cancellationToken).ConfigureAwait(false);
        return models.Select(m => m.Name)
            .Where(name => !name.Contains("embed", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Loads <paramref name="model"/> into memory with the same context size as the chat, so the first question
    /// doesn't wait for it (12 s in Step 1). An empty prompt only loads the model.
    /// </summary>
    public async Task PreloadAsync(string model, CancellationToken cancellationToken)
    {
        var request = new GenerateRequest
        {
            Model = model,
            Prompt = "",
            Options = new RequestOptions { NumCtx = ChatClientFactory.ContextTokens },
        };
        await foreach (GenerateResponseStream? _ in _ollama.GenerateAsync(request, cancellationToken).ConfigureAwait(false))
        {
        }
    }

    public void Dispose() => _ollama.Dispose();
}
