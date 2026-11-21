using Microsoft.Extensions.AI;
using OllamaSharp;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>Turns texts into vectors; Ollama in the host, a fake in tests.</summary>
public interface IEmbedder
{
    string Model { get; }

    Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);
}

/// <summary>An installed Ollama embedding model (never pulled); vectors come back normalized to length 1.</summary>
public sealed class OllamaEmbedder : IEmbedder, IDisposable
{
    private readonly OllamaApiClient _client;

    public OllamaEmbedder(string model)
    {
        Model = model;
        _client = new OllamaApiClient(LoopbackHttp.Create(LoopbackHttp.Ollama, TimeSpan.FromMinutes(5)), model);
    }

    public string Model { get; }

    public async Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        GeneratedEmbeddings<Embedding<float>> result = await ((IEmbeddingGenerator<string, Embedding<float>>)_client)
            .GenerateAsync(texts, cancellationToken: cancellationToken).ConfigureAwait(false);
        return result.Select(e => VectorMath.Normalized(e.Vector.ToArray())).ToArray();
    }

    public void Dispose() => _client.Dispose();
}

/// <summary>Vectors of length 1, so cosine similarity is a dot product. Pure.</summary>
public static class VectorMath
{
    public static float[] Normalized(float[] v)
    {
        double sum = 0;
        foreach (float x in v)
        {
            sum += x * (double)x;
        }

        if (sum == 0)
        {
            return v;
        }

        float scale = (float)(1 / Math.Sqrt(sum));
        var result = new float[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            result[i] = v[i] * scale;
        }

        return result;
    }

    public static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        int n = Math.Min(a.Length, b.Length);
        float sum = 0;
        int i = 0;
        int width = System.Numerics.Vector<float>.Count;
        if (System.Numerics.Vector.IsHardwareAccelerated)
        {
            var acc = System.Numerics.Vector<float>.Zero;
            for (; i <= n - width; i += width)
            {
                acc += new System.Numerics.Vector<float>(a[i..]) * new System.Numerics.Vector<float>(b[i..]);
            }

            sum = System.Numerics.Vector.Sum(acc);
        }

        for (; i < n; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }
}
