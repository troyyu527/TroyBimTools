namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>
/// The only place the host creates HTTP clients, and it accepts only this computer's addresses (localhost,
/// 127.0.0.1, ::1): the offline promise (N1) is enforced here, not just intended.
/// </summary>
public static class LoopbackHttp
{
    /// <summary>Ollama's local API.</summary>
    public static readonly Uri Ollama = new("http://localhost:11434");

    /// <exception cref="ArgumentException"><paramref name="baseAddress"/> is not on this computer.</exception>
    public static HttpClient Create(Uri baseAddress, TimeSpan timeout)
    {
        EnsureLoopback(baseAddress);
        // No proxy: a system proxy would send even a localhost request off the machine.
        var handler = new SocketsHttpHandler { UseProxy = false };
        return new HttpClient(handler) { BaseAddress = baseAddress, Timeout = timeout };
    }

    public static void EnsureLoopback(Uri address)
    {
        if (!address.IsAbsoluteUri || !address.IsLoopback)
        {
            throw new ArgumentException($"Only addresses on this computer are allowed, not {address}", nameof(address));
        }
    }
}
