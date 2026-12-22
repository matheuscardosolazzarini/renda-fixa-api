using System.Net;
using System.Net.Sockets;
using System.Text;

namespace FixedIncome.Infrastructure.Tests.Providers;

// Servidor local no papel do SGS. Nas primeiras requisições manda o cabeçalho e goteja um corpo que
// nunca termina; nas seguintes responde as cotações. TcpListener porque é preciso deixar o corpo
// incompleto sem referenciar o ASP.NET neste projeto.
internal sealed class SlowSgsServerStub : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly HttpStatusCode _slowStatus;
    private readonly int _slowResponses;
    private readonly Task _accepting;
    private int _requests;

    public SlowSgsServerStub(int slowResponses, HttpStatusCode slowStatus = HttpStatusCode.OK)
    {
        _slowResponses = slowResponses;
        _slowStatus = slowStatus;
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public Uri Url => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/");

    public int Requests => Volatile.Read(ref _requests);

    public async ValueTask DisposeAsync()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        // Derruba as conexões abertas, o que também solta um cliente preso lendo o corpo.
        await _stop.CancelAsync();
        _listener.Stop();
        await _accepting;
    }

    private async Task AcceptAsync()
    {
        var connections = new List<Task>();

        try
        {
            while (true)
            {
                connections.Add(RespondAsync(await _listener.AcceptTcpClientAsync(_stop.Token)));
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }

        await Task.WhenAll(connections);
    }

    private async Task RespondAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var reader = new StreamReader(stream, Encoding.ASCII);
                var requestLine = await reader.ReadLineAsync(_stop.Token);
                while (!string.IsNullOrEmpty(await reader.ReadLineAsync(_stop.Token)))
                {
                }

                if (Interlocked.Increment(ref _requests) <= _slowResponses)
                {
                    await WriteAsync(stream, Header(_slowStatus, 100_000) + "[");
                    while (true)
                    {
                        await Task.Delay(50, _stop.Token);
                        await WriteAsync(stream, " ");
                    }
                }

                var body = requestLine!.Contains("bcdata.sgs.433")
                    ? """[{"data":"01/03/2025","valor":"0.56"},{"data":"01/04/2025","valor":"0.43"}]"""
                    : """[{"data":"16/04/2025","valor":"0.055132"},{"data":"17/04/2025","valor":"0.055133"}]""";
                await WriteAsync(stream, Header(HttpStatusCode.OK, body.Length) + body);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException)
            {
                // O cliente desistiu da leitura ou o servidor está sendo encerrado.
            }
        }
    }

    private static string Header(HttpStatusCode status, int length) =>
        $"HTTP/1.1 {(int)status} {status}\r\nContent-Type: application/json\r\n" +
        $"Content-Length: {length}\r\nConnection: close\r\n\r\n";

    private async Task WriteAsync(NetworkStream stream, string text) =>
        await stream.WriteAsync(Encoding.ASCII.GetBytes(text), _stop.Token);
}
