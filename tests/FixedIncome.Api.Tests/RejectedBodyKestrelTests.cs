using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace FixedIncome.Api.Tests;

// Processo real: o TestServer não aplica o limite de tamanho nem a taxa mínima do corpo do Kestrel.
public sealed class RejectedBodyKestrelTests(RejectedBodyKestrelTests.ApiProcess api)
    : IClassFixture<RejectedBodyKestrelTests.ApiProcess>
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Corpo_acima_do_limite_do_servidor_da_413() =>
        // Só o cabeçalho: se o corpo continuasse indo, a conexão poderia fechar antes da leitura da resposta.
        await AssertRejectedAsync(
            "grande", "Content-Length: 31000000\r\n", string.Empty,
            413, "Os dados enviados são grandes demais.");

    [Fact]
    public async Task Corpo_que_para_de_chegar_da_408() =>
        await AssertRejectedAsync(
            "parado", "Content-Length: 500\r\n", "{\"name\":\"a\"",
            408, "Não foi possível concluir o pedido.");

    [Fact]
    public async Task Corpo_chunked_malformado_da_400() =>
        await AssertRejectedAsync(
            "chunked", "Transfer-Encoding: chunked\r\n", "ZZ\r\n{}\r\n0\r\n\r\n",
            400, "Não conseguimos ler os dados enviados. Confira e tente de novo.");

    [Fact]
    public async Task Corpo_chunked_com_tamanho_de_pedaco_grande_demais_da_400() =>
        await AssertRejectedAsync(
            "pedaco", "Transfer-Encoding: chunked\r\n", "80000000\r\n{}\r\n0\r\n\r\n",
            400, "Não conseguimos ler os dados enviados. Confira e tente de novo.");

    [Fact]
    public async Task Corpo_de_16384_bytes_com_tamanho_declarado_e_lido() =>
        await AssertReadAsync("no-limite", "Content-Length: 16384\r\n", BodyWith(16_384));

    [Fact]
    public async Task Corpo_de_16385_bytes_com_tamanho_declarado_da_413() =>
        await AssertRejectedAsync(
            "um-acima", "Content-Length: 16385\r\n", string.Empty,
            413, "Os dados enviados são grandes demais.");

    // Em chunked o Kestrel conta também a marcação dos pedaços, então o corpo útil aceito é menor.
    [Fact]
    public async Task Corpo_de_16370_bytes_num_pedaco_so_e_lido() =>
        await AssertReadAsync(
            "pedaco-cabe", "Transfer-Encoding: chunked\r\n", $"3FF2\r\n{BodyWith(16_370)}\r\n0\r\n\r\n");

    [Fact]
    public async Task Corpo_de_16384_bytes_num_pedaco_so_da_413() =>
        await AssertRejectedAsync(
            "pedaco-estoura", "Transfer-Encoding: chunked\r\n", $"4000\r\n{BodyWith(16_384)}\r\n0\r\n\r\n",
            413, "Os dados enviados são grandes demais.");

    // JSON com o tamanho pedido e sem os campos obrigatórios: recusado com 400 antes do banco.
    private static string BodyWith(int bytes)
    {
        const string start = "{\"name\":\"";
        const string end = "\"}";

        return start + new string('a', bytes - start.Length - end.Length) + end;
    }

    // RN-23: sem token o pedido nem chega à leitura do corpo (D-8).
    [Theory]
    [InlineData("sem-token-grande", "Content-Length: 31000000\r\n")]
    [InlineData("sem-token-pedacos", "Transfer-Encoding: chunked\r\n")]
    public async Task Sem_token_o_corpo_nao_e_lido_e_a_resposta_e_401(string testCase, string lengthHeader)
    {
        // Arrange
        var request = RawPost($"/api/assets?caso={testCase}", lengthHeader, string.Empty, string.Empty);

        // Act
        var (status, _, responseBody) = await SendRawAsync(api.Port, request);

        // Assert
        Assert.Equal(401, status);
        Assert.Contains("\"message\":\"Entre na sua conta para continuar.\"", responseBody);
    }

    private static string Bearer() =>
        $"Authorization: Bearer {TestIdentityProvider.CreateToken(TestIdentityProvider.AccountId)}\r\n";

    private static string RawPost(string path, string lengthHeader, string body, string authorizationHeader) =>
        $"POST {path} HTTP/1.1\r\nHost: localhost\r\nContent-Type: application/json\r\n"
        + $"{authorizationHeader}{lengthHeader}Connection: close\r\n\r\n{body}";

    private async Task AssertReadAsync(string testCase, string lengthHeader, string body)
    {
        // Arrange
        var path = $"/api/assets?caso={testCase}";
        var request = RawPost(path, lengthHeader, body, Bearer());
        var logStart = api.LogLength;

        // Act
        var (status, _, responseBody) = await SendRawAsync(api.Port, request);
        var log = await api.WaitForLogAsync($@"Request finished .*caso={testCase} ", logStart);

        // Assert
        Assert.Equal(400, status);
        Assert.Contains("\"statusCode\":400,", responseBody);
        Assert.DoesNotContain("fail:", log);
    }

    private async Task AssertRejectedAsync(
        string testCase, string lengthHeader, string body, int expectedStatus, string expectedMessage)
    {
        // Arrange
        var path = $"/api/assets?caso={testCase}";
        var request = RawPost(path, lengthHeader, body, Bearer());

        // A saída do processo é compartilhada pelos casos: interessa só o que vier deste pedido.
        var logStart = api.LogLength;

        // Act
        var (status, headers, responseBody) = await SendRawAsync(api.Port, request);
        var log = await api.WaitForLogAsync($@"Request finished .*caso={testCase} ", logStart);

        // Assert
        Assert.Equal(expectedStatus, status);
        // RN-25: o erro escrito por fora do resto do pipeline também leva o cabeçalho.
        Assert.Contains("\r\nCache-Control: no-store\r\n", headers + "\r\n");
        Assert.Equal(
            $$"""{"statusCode":{{expectedStatus}},"success":false,"message":"{{expectedMessage}}","data":null,"fields":[]}""",
            responseBody);
        Assert.DoesNotContain("fail:", log);
        Assert.Contains("info: FixedIncome.Api.Middleware.ExceptionHandlingMiddleware", log);
    }

    private static async Task<(int Status, string Headers, string Body)> SendRawAsync(int port, string request)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", port, timeout.Token);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request), timeout.Token);

        using var received = new MemoryStream();
        var buffer = new byte[4096];
        // O fim do chunked marca a resposta completa, sem depender de como o servidor fecha a conexão.
        while (!received.ToArray().AsSpan().EndsWith("0\r\n\r\n"u8))
        {
            var read = await stream.ReadAsync(buffer, timeout.Token);
            if (read == 0)
            {
                break;
            }

            received.Write(buffer, 0, read);
        }

        return Parse(received.ToArray());
    }

    private static (int Status, string Headers, string Body) Parse(byte[] response)
    {
        var headerEnd = response.AsSpan().IndexOf("\r\n\r\n"u8);
        var headers = Encoding.ASCII.GetString(response, 0, headerEnd);
        var status = int.Parse(headers.Split(' ')[1], CultureInfo.InvariantCulture);
        var rest = response.AsSpan(headerEnd + 4);
        if (!headers.Contains("Transfer-Encoding: chunked", StringComparison.OrdinalIgnoreCase))
        {
            return (status, headers, Encoding.UTF8.GetString(rest));
        }

        using var body = new MemoryStream();
        while (true)
        {
            var lineEnd = rest.IndexOf("\r\n"u8);
            var size = int.Parse(Encoding.ASCII.GetString(rest[..lineEnd]), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (size == 0)
            {
                return (status, headers, Encoding.UTF8.GetString(body.ToArray()));
            }

            body.Write(rest.Slice(lineEnd + 2, size));
            rest = rest[(lineEnd + 2 + size + 2)..];
        }
    }

    public class ApiProcess : IAsyncLifetime
    {
        private readonly StringBuilder _output = new();
        private Process? _process;

        public int Port { get; private set; }

        public async Task InitializeAsync()
        {
            var apiDirectory = Path.GetDirectoryName(typeof(Program).Assembly.Location)!;
            var startInfo = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = apiDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add(Path.Combine(apiDirectory, "FixedIncome.Api.dll"));
            startInfo.ArgumentList.Add("--IndexRatesImport:Enabled=false");

            startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
            startInfo.Environment["DOTNET_ENVIRONMENT"] = "Production";
            startInfo.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
            // O corpo é recusado antes de qualquer acesso ao banco.
            startInfo.Environment["ConnectionStrings__DefaultConnection"] =
                "Host=sem-banco;Database=teste;Username=teste;Password=teste";
            // Aqui, e não no Configure, que as classes derivadas sobrescrevem.
            startInfo.Environment["Auth__JwksUrl"] = TestIdentityProvider.JwksUrl;
            Configure(startInfo);

            _process = new Process { StartInfo = startInfo };
            _process.OutputDataReceived += (_, e) => Append(e.Data);
            _process.ErrorDataReceived += (_, e) => Append(e.Data);

            try
            {
                _process.Start();
                _process.BeginOutputReadLine();
                _process.BeginErrorReadLine();

                const string listening = @"Now listening on: http://127\.0\.0\.1:(\d+)";
                var log = await WaitForLogAsync(listening);
                Port = int.Parse(Regex.Match(log, listening).Groups[1].Value, CultureInfo.InvariantCulture);
            }
            catch
            {
                await DisposeAsync();
                throw;
            }
        }

        protected virtual void Configure(ProcessStartInfo startInfo)
        {
            // O "Request finished" do hosting marca que o log do pedido já saiu por inteiro.
            startInfo.ArgumentList.Add("--Logging:LogLevel:Default=Information");
            startInfo.ArgumentList.Add("--Logging:LogLevel:Microsoft.AspNetCore=Information");
        }

        public int LogLength
        {
            get
            {
                lock (_output)
                {
                    return _output.Length;
                }
            }
        }

        public async Task<string> WaitForLogAsync(string pattern, int start = 0)
        {
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                string log;
                lock (_output)
                {
                    log = _output.ToString(start, _output.Length - start);
                }

                if (Regex.IsMatch(log, pattern))
                {
                    return log;
                }

                if (elapsed.Elapsed > Timeout || _process!.HasExited)
                {
                    throw new InvalidOperationException($"A API não registrou \"{pattern}\". Saída:\n{log}");
                }

                await Task.Delay(50);
            }
        }

        public async Task DisposeAsync()
        {
            if (_process is null)
            {
                return;
            }

            try
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync();
            }
            catch (InvalidOperationException)
            {
                // Não chegou a iniciar.
            }

            _process.Dispose();
            _process = null;
        }

        private void Append(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (_output)
            {
                _output.Append(line).Append('\n');
            }
        }
    }
}
