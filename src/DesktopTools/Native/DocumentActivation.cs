using System.IO.Pipes;
using System.Text;

namespace DesktopTools.Native;

internal static class DocumentActivation
{
    private static readonly string Name = "DesktopTools.Document." + System.Diagnostics.Process.GetCurrentProcess().SessionId;
    internal static string? Parse(string[] args) =>
        args is [var path] && path.Length is > 3 and <= 32767 && char.IsAsciiLetter(path[0]) &&
        path[1] == ':' && path[2] is '\\' or '/' && !path.AsSpan(2).Contains(':') && !path.Contains('\0') &&
        Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase) ? path : null;

    internal static async Task SendAsync(string path, CancellationToken token, string? testName = null)
    {
        using var pipe = new NamedPipeClientStream(".", testName ?? Name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(4000, token).ConfigureAwait(false);
        var data = Encoding.Unicode.GetBytes(path);
        await pipe.WriteAsync(BitConverter.GetBytes(data.Length), token).ConfigureAwait(false);
        await pipe.WriteAsync(data, token).ConfigureAwait(false);
        byte[] ack = new byte[1];
        await pipe.ReadExactlyAsync(ack, token).ConfigureAwait(false);
        if (ack[0] != 1) throw new IOException();
    }

    internal static async Task ListenAsync(Action<string> receive, CancellationToken token, string? testName = null)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(testName ?? Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(3000);
                byte[] header = new byte[4];
                await pipe.ReadExactlyAsync(header, timeout.Token).ConfigureAwait(false);
                int length = BitConverter.ToInt32(header);
                if (length is < 2 or > 65534 || length % 2 != 0) continue;
                var data = new byte[length];
                await pipe.ReadExactlyAsync(data, timeout.Token).ConfigureAwait(false);
                if (Parse([Encoding.Unicode.GetString(data)]) is not { } path) continue;
                receive(path);
                await pipe.WriteAsync(new byte[] { 1 }, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(150).ConfigureAwait(false);
            }
        }
    }
}
