using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UsbHelper.App.Update;

namespace UsbHelper.App.Tests;

public sealed class UpdateClientTests
{
    [Fact]
    public async Task TheClientAsksForACompressedAnswerAndReadsIt()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var asked = "";
        var serving = Task.Run(async () =>
        {
            using var connection = await server.AcceptTcpClientAsync();
            var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            while (await reader.ReadLineAsync() is { Length: > 0 } line)
            {
                asked += line + "\n";
            }
            using var body = new MemoryStream();
            using (var gzip = new GZipStream(body, CompressionLevel.Fastest, leaveOpen: true))
            {
                gzip.Write("[]"u8);
            }
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Encoding: gzip\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
            await stream.WriteAsync(body.ToArray());
        });
        using var http = UpdateCheck.Client();

        var answer = await http.GetStringAsync($"http://localhost:{((IPEndPoint)server.LocalEndpoint).Port}/");
        await serving;

        Assert.Equal("[]", answer);
        Assert.Contains("Accept-Encoding: gzip", asked);
    }
}
