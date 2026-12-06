using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MyMinimalist.Ipc;

/// <summary>
/// The service and the window talk over a named pipe, one JSON request and one JSON reply per connection,
/// each a single line of UTF-8.
/// </summary>
internal static class PipeIo
{
    private const int MaxMessageBytes = 1 << 20;

    public static async Task<string?> ReadLineAsync(Stream stream, CancellationToken cancel)
    {
        using var message = new MemoryStream();
        var chunk = new byte[4096];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancel).ConfigureAwait(false);
            if (read == 0) break;
            var newline = System.Array.IndexOf(chunk, (byte)'\n', 0, read);
            if (newline >= 0)
            {
                message.Write(chunk, 0, newline);
                return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            }
            message.Write(chunk, 0, read);
            if (message.Length > MaxMessageBytes) throw new InvalidDataException("Message too large.");
        }
        return message.Length == 0 ? null : Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
    }

    public static async Task WriteLineAsync(Stream stream, string text, CancellationToken cancel)
    {
        var bytes = Encoding.UTF8.GetBytes(text + "\n");
        await stream.WriteAsync(bytes, cancel).ConfigureAwait(false);
        await stream.FlushAsync(cancel).ConfigureAwait(false);
    }
}
