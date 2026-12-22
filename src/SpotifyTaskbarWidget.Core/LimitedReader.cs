using System.Buffers;

namespace SpotifyTaskbarWidget.Core;

public static class LimitedReader
{
    // null: the stream is longer than the limit. A correct expected length saves growing and copying the result.
    public static async Task<byte[]?> ReadAsync(Stream stream, int expectedLength, int limit, CancellationToken ct)
    {
        var memory = new MemoryStream(Math.Min(expectedLength, limit));
        var chunk = ArrayPool<byte>.Shared.Rent(32 * 1024);
        try
        {
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (memory.Length + read > limit) return null;
                memory.Write(chunk, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
        return memory.Length == memory.Capacity ? memory.GetBuffer() : memory.ToArray();
    }
}
