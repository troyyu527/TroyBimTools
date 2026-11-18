using System.Buffers.Binary;
using System.Text.Json;

namespace RevitBimAiAgent.Protocol;

/// <summary>
/// Messages on the pipe: a 4-byte little-endian length, then that many bytes of UTF-8 JSON. Reads wait for
/// the whole message however the bytes arrive.
/// </summary>
public static class PipeFraming
{
    /// <summary>Larger messages are refused on both sides (a corrupt length must not allocate gigabytes).</summary>
    public const int MaxMessageBytes = 16 * 1024 * 1024;

    public static async Task WriteAsync(Stream stream, PipeMessage message, CancellationToken cancellationToken = default)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, PipeMessage.Json);
        if (json.Length > MaxMessageBytes)
        {
            throw new InvalidOperationException($"Message of {json.Length} bytes is larger than {MaxMessageBytes}");
        }

        byte[] frame = new byte[4 + json.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, json.Length);
        json.CopyTo(frame, 4);
        await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The next message, or null when the other side closed the pipe between messages.</summary>
    /// <exception cref="EndOfStreamException">The pipe closed in the middle of a message.</exception>
    public static async Task<PipeMessage?> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        byte[] header = new byte[4];
        int read = await FillAsync(stream, header, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return null;
        }

        if (read < header.Length)
        {
            throw new EndOfStreamException("The pipe closed in the middle of a message header");
        }

        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > MaxMessageBytes)
        {
            throw new InvalidDataException($"Bad message length {length}");
        }

        byte[] json = new byte[length];
        if (await FillAsync(stream, json, cancellationToken).ConfigureAwait(false) < length)
        {
            throw new EndOfStreamException("The pipe closed in the middle of a message");
        }

        return JsonSerializer.Deserialize<PipeMessage>(json, PipeMessage.Json)
            ?? throw new InvalidDataException("Empty message");
    }

    /// <summary>Reads until <paramref name="buffer"/> is full or the stream ends; returns the bytes read.</summary>
    private static async Task<int> FillAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                break;
            }

            total += n;
        }

        return total;
    }
}
