using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Tamp.Http.Tests;

/// <summary>
/// A server on 127.0.0.1 that records each request exactly as it arrived (request line, headers, body) and answers
/// <c>200 {}</c>. For what a message handler cannot show: the bytes on the wire and which host they reached.
/// Handles one connection at a time and requests with a Content-Length only.
/// </summary>
internal sealed class LoopbackServer : IDisposable
{
    private const string Reply =
        "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly List<string> _requests = [];

    public LoopbackServer()
    {
        _listener.Start();
        Url = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/");
        _ = AcceptLoopAsync();
    }

    public Uri Url { get; }

    /// <summary>Requests so far. Recorded before the reply is written, so a caller that has its response sees its request.</summary>
    public IReadOnlyList<string> Requests
    {
        get { lock (_requests) return [.. _requests]; }
    }

    private async Task AcceptLoopAsync()
    {
        while (true)
        {
            TcpClient connection;
            try
            {
                connection = await _listener.AcceptTcpClientAsync();
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                return; // disposed
            }

            using (connection)
            {
                try
                {
                    await ServeAsync(connection.GetStream());
                }
                catch (IOException)
                {
                    // The client went away; its own call reports that.
                }
            }
        }
    }

    private async Task ServeAsync(NetworkStream stream)
    {
        var received = new StringBuilder();
        var buffer = new byte[4096];
        int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            received.Append(Encoding.Latin1.GetString(buffer, 0, read));
            var text = received.ToString();
            if (!IsComplete(text)) continue;
            lock (_requests) _requests.Add(text);
            await stream.WriteAsync(Encoding.ASCII.GetBytes(Reply));
            return;
        }
    }

    private static bool IsComplete(string request)
    {
        const string lengthHeader = "\r\nContent-Length: ";
        var end = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (end < 0) return false;
        var at = request.IndexOf(lengthHeader, StringComparison.OrdinalIgnoreCase);
        if (at < 0 || at > end) return true;
        var start = at + lengthHeader.Length;
        var length = int.Parse(request.AsSpan(start, request.IndexOf("\r\n", start, StringComparison.Ordinal) - start), CultureInfo.InvariantCulture);
        return request.Length - (end + 4) >= length;
    }

    public void Dispose() => _listener.Stop();
}
