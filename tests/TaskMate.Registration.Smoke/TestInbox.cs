using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

sealed class TestInbox : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 2527);
    private readonly ConcurrentDictionary<string, string> codes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Task pump;

    public TestInbox()
    {
        listener.Start();
        pump = ReceiveAsync();
    }

    public string TakeCode(string email) => codes.TryRemove(email, out var code)
        ? code : throw new InvalidOperationException("The test inbox did not receive the verification code.");

    private async Task ReceiveAsync()
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var reader = new StreamReader(client.GetStream(), leaveOpen: true);
            using var writer = new StreamWriter(client.GetStream(), leaveOpen: true) { AutoFlush = true, NewLine = "\r\n" };
            await writer.WriteLineAsync("220 TaskMate test inbox");
            var email = string.Empty;
            var receiving = false;
            while (await reader.ReadLineAsync() is { } line)
            {
                if (receiving && line != ".")
                {
                    var match = Regex.Match(line, @"code is (\d{6})");
                    if (match.Success && email.Length > 0) codes[email] = match.Groups[1].Value;
                    continue;
                }
                var operation = line.Split(' ', 2)[0];
                if (operation == "RCPT") email = line[(line.IndexOf('<') + 1)..line.LastIndexOf('>')];
                receiving = operation == "DATA";
                await writer.WriteLineAsync(operation switch
                {
                    "DATA" => "354 End with a single period",
                    "QUIT" => "221 Closing",
                    _ => "250 OK",
                });
                if (operation == "QUIT") break;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        listener.Stop();
        try { await pump; }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException) { }
    }
}
