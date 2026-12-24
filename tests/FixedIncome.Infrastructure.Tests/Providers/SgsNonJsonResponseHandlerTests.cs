using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using FixedIncome.Application.Providers;
using FixedIncome.Domain.Enums;
using FixedIncome.Infrastructure.Providers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly.Timeout;

namespace FixedIncome.Infrastructure.Tests.Providers;

public class SgsNonJsonResponseHandlerTests
{
    private const string Html = "<html><body>Bad gateway</body></html>";
    private const string JsonTruncado = """[{"data":"26/10/2026","valor":""";
    private const string Json = """[{"data":"26/10/2026","valor":"0.050788"}]""";

    // Sem a correção, a leitura nunca termina: o teste falha em vez de travar a suíte.
    private static readonly TimeSpan LimiteDoTeste = TimeSpan.FromSeconds(8);

    [Fact]
    public async Task Resposta_com_corpo_html_do_sgs_e_tratada_como_falha_transitoria()
    {
        // Arrange
        // A primeira tentativa recebe HTML no lugar do JSON; a segunda, a cotação.
        var primario = new RespostasEmSequenciaHandler((HttpStatusCode.OK, Html), (HttpStatusCode.OK, Json));
        using var services = CriarServicosComPipelineReal(primario);
        var provider = services.GetRequiredService<IIndexRateProvider>();

        // Act
        var rates = (await provider.FetchAsync(IndexType.Cdi, new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 27))).ToList();

        // Assert
        var rate = Assert.Single(rates);
        Assert.Equal(new DateOnly(2026, 10, 26), rate.ReferenceDate);
        Assert.Equal(2, primario.Requisicoes);
    }

    [Fact]
    public async Task Corpo_html_em_todas_as_tentativas_propaga_a_falha_depois_de_esgotar_o_retry()
    {
        // Arrange
        var primario = new RespostasEmSequenciaHandler((HttpStatusCode.OK, Html));
        using var services = CriarServicosComPipelineReal(primario);
        var provider = services.GetRequiredService<IIndexRateProvider>();

        // Act
        var act = () => provider.FetchAsync(IndexType.Cdi, new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 27));

        // Assert
        // 1 tentativa inicial + 3 repetições do retry padrão.
        var exception = await Assert.ThrowsAsync<HttpRequestException>(act);
        Assert.Contains("não é JSON", exception.Message);
        Assert.Equal(4, primario.Requisicoes);
    }

    [Fact]
    public async Task Resposta_com_json_truncado_do_sgs_e_tratada_como_falha_transitoria()
    {
        // Arrange
        // A primeira tentativa recebe o JSON cortado no meio; a segunda, a cotação.
        var primario = new RespostasEmSequenciaHandler((HttpStatusCode.OK, JsonTruncado), (HttpStatusCode.OK, Json));
        using var services = CriarServicosComPipelineReal(primario);
        var provider = services.GetRequiredService<IIndexRateProvider>();

        // Act
        var rates = (await provider.FetchAsync(IndexType.Cdi, new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 27))).ToList();

        // Assert
        var rate = Assert.Single(rates);
        Assert.Equal(new DateOnly(2026, 10, 26), rate.ReferenceDate);
        Assert.Equal(2, primario.Requisicoes);
    }

    [Fact]
    public async Task Json_truncado_em_todas_as_tentativas_propaga_a_falha_depois_de_esgotar_o_retry()
    {
        // Arrange
        var primario = new RespostasEmSequenciaHandler((HttpStatusCode.OK, JsonTruncado));
        using var services = CriarServicosComPipelineReal(primario);
        var provider = services.GetRequiredService<IIndexRateProvider>();

        // Act
        var act = () => provider.FetchAsync(IndexType.Cdi, new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 27));

        // Assert
        // 1 tentativa inicial + 3 repetições do retry padrão.
        var exception = await Assert.ThrowsAsync<HttpRequestException>(act);
        Assert.Contains("não é JSON", exception.Message);
        Assert.Equal(4, primario.Requisicoes);
    }

    [Theory]
    [InlineData("""[{"data":"26/10/2026","valor":"0.050788"}]""")]
    [InlineData("""{"erro":{"statusCode":404}}""")]
    [InlineData("""   [] """)]
    public async Task Corpo_json_passa_sem_alteracao_e_continua_legivel(string corpo)
    {
        // Arrange
        using var client = CriarClienteComHandler(new RespostasEmSequenciaHandler((HttpStatusCode.OK, corpo)));

        // Act
        using var response = await client.GetAsync("dados");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(corpo, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Service Unavailable")]
    [InlineData("<!DOCTYPE html><html></html>")]
    [InlineData("""[{"data":"26/10/2026","valor":""")]
    [InlineData("{")]
    [InlineData("[1,2")]
    [InlineData("""{"a":1}}""")]
    public async Task Corpo_que_nao_e_json_com_status_de_sucesso_lanca_http_request_exception(string corpo)
    {
        // Arrange
        using var client = CriarClienteComHandler(new RespostasEmSequenciaHandler((HttpStatusCode.OK, corpo)));

        // Act
        var act = () => client.GetAsync("dados");

        // Assert
        var exception = await Assert.ThrowsAsync<HttpRequestException>(act);
        Assert.Equal(HttpStatusCode.OK, exception.StatusCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Status_de_erro_com_corpo_html_passa_sem_alteracao_para_o_provedor_decidir(HttpStatusCode status)
    {
        // Arrange
        using var client = CriarClienteComHandler(new RespostasEmSequenciaHandler((status, Html)));

        // Act
        using var response = await client.GetAsync("dados");

        // Assert
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(Html, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Mensagem_da_excecao_traz_o_inicio_do_corpo_limitado()
    {
        // Arrange
        var corpoLongo = "<html>" + new string('x', 1000);
        using var client = CriarClienteComHandler(new RespostasEmSequenciaHandler((HttpStatusCode.OK, corpoLongo)));

        // Act
        var act = () => client.GetAsync("dados");

        // Assert
        var exception = await Assert.ThrowsAsync<HttpRequestException>(act);
        Assert.Contains("<html>", exception.Message);
        Assert.True(exception.Message.Length < 300, $"Mensagem com {exception.Message.Length} caracteres.");
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Corpo_que_nunca_termina_para_quando_o_token_e_cancelado_e_descarta_a_resposta(HttpStatusCode status)
    {
        // Arrange
        var content = new CorpoSemFim();
        var handler = new SgsNonJsonResponseHandler { InnerHandler = new RespostaFixaHandler(status, content) };
        // HttpMessageInvoker não lê o corpo por conta própria: só o handler pode parar no token.
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, SgsIndexRateProvider.BaseAddress);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        // Act
        var act = () => invoker.SendAsync(request, cts.Token).WaitAsync(LimiteDoTeste);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
        Assert.True(content.Descartado);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Corpo_que_nao_termina_em_todas_as_tentativas_vira_falha_por_tempo(HttpStatusCode status)
    {
        // Arrange
        await using var server = new SlowSgsServerStub(slowResponses: int.MaxValue, status);
        using var services = CriarServicosComServidor(server, TimeSpan.FromMilliseconds(300));
        var provider = services.GetRequiredService<IIndexRateProvider>();

        // Act
        var act = () => provider.FetchAsync(IndexType.Cdi, new DateOnly(2025, 4, 16), new DateOnly(2025, 4, 17))
            .WaitAsync(LimiteDoTeste);

        // Assert
        // Sem número exato: com limite curto, numa máquina carregada uma tentativa pode estourar antes
        // de chegar ao servidor.
        await Assert.ThrowsAsync<TimeoutRejectedException>(act);
        Assert.True(server.Requests > 1, $"Tentativas no servidor: {server.Requests}.");
    }

    [Fact]
    public async Task Segunda_tentativa_devolve_as_cotacoes_quando_o_corpo_da_primeira_nao_termina()
    {
        // Arrange
        await using var server = new SlowSgsServerStub(slowResponses: 1);
        // Folga para a tentativa que responde bem não estourar numa máquina carregada.
        using var services = CriarServicosComServidor(server, TimeSpan.FromSeconds(3));
        var provider = services.GetRequiredService<IIndexRateProvider>();

        // Act
        var rates = await provider.FetchAsync(IndexType.Cdi, new DateOnly(2025, 4, 16), new DateOnly(2025, 4, 17))
            .WaitAsync(LimiteDoTeste);

        // Assert
        Assert.Equal(
            new[] { new DateOnly(2025, 4, 16), new DateOnly(2025, 4, 17) },
            rates.Select(r => r.ReferenceDate).ToArray());
        Assert.Equal(2, server.Requests);
        // O limite curto do teste vale por cima do configurado em AddInfrastructure.
        var options = services.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>()
            .Get("IIndexRateProvider-standard");
        Assert.Equal(TimeSpan.FromSeconds(3), options.AttemptTimeout.Timeout);
    }

    // D-3: 1 MB de resposta, o limite aceito e o primeiro byte acima dele.
    private const int LimiteDeBytes = 1_048_576;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Resposta_de_exatamente_1_mb_e_aceita_e_chega_inteira(bool comTamanhoDeclarado)
    {
        // Arrange
        var content = new CorpoEmBlocosStub(JsonComTamanho(LimiteDeBytes), comTamanhoDeclarado);
        using var client = CriarClienteComHandler(new RespostaFixaHandler(HttpStatusCode.OK, content));

        // Act
        using var response = await client.GetAsync("dados");

        // Assert
        Assert.Equal(LimiteDeBytes, (await response.Content.ReadAsByteArrayAsync()).Length);
    }

    [Fact]
    public async Task Tamanho_declarado_um_byte_acima_de_1_mb_e_recusado_sem_ler_o_corpo()
    {
        // Arrange
        var content = new CorpoEmBlocosStub(JsonComTamanho(LimiteDeBytes + 1), comTamanhoDeclarado: true);
        using var client = CriarClienteComHandler(new RespostaFixaHandler(HttpStatusCode.OK, content));

        // Act
        var act = () => client.GetAsync("dados");

        // Assert
        await Assert.ThrowsAsync<InvalidDataException>(act);
        Assert.Equal(0, content.BlocosEnviados);
        Assert.True(content.Descartado);
    }

    [Fact]
    public async Task Corpo_sem_tamanho_declarado_um_byte_acima_de_1_mb_e_recusado()
    {
        // Arrange
        var content = new CorpoEmBlocosStub(JsonComTamanho(LimiteDeBytes + 1), comTamanhoDeclarado: false);
        using var client = CriarClienteComHandler(new RespostaFixaHandler(HttpStatusCode.OK, content));

        // Act
        var act = () => client.GetAsync("dados");

        // Assert
        await Assert.ThrowsAsync<InvalidDataException>(act);
        Assert.True(content.Descartado);
    }

    [Fact]
    public async Task Leitura_sem_tamanho_declarado_para_no_primeiro_bloco_que_passa_de_1_mb()
    {
        // Arrange
        // 100 blocos de 64 KB: 16 fecham 1 MB e o 17º passa.
        var content = new CorpoEmBlocosStub(new byte[100 * 65_536], comTamanhoDeclarado: false);
        using var client = CriarClienteComHandler(new RespostaFixaHandler(HttpStatusCode.OK, content));

        // Act
        var act = () => client.GetAsync("dados");

        // Assert
        await Assert.ThrowsAsync<InvalidDataException>(act);
        Assert.Equal(17, content.BlocosEnviados);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, true)]
    [InlineData(HttpStatusCode.NotFound, false)]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    public async Task Resposta_de_erro_acima_de_1_mb_tambem_e_recusada(HttpStatusCode status, bool comTamanhoDeclarado)
    {
        // Arrange
        var content = new CorpoEmBlocosStub(new byte[LimiteDeBytes + 1], comTamanhoDeclarado);
        using var client = CriarClienteComHandler(new RespostaFixaHandler(status, content));

        // Act
        var act = () => client.GetAsync("dados");

        // Assert
        await Assert.ThrowsAsync<InvalidDataException>(act);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Resposta_acima_de_1_mb_nao_e_pedida_de_novo(HttpStatusCode status)
    {
        // Arrange
        var primario = new RespostasEmSequenciaHandler((status, new string(' ', LimiteDeBytes + 1)));
        using var services = CriarServicosComPipelineReal(primario);
        var provider = services.GetRequiredService<IIndexRateProvider>();

        // Act
        var act = () => provider.FetchAsync(IndexType.Cdi, new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 27));

        // Assert
        await Assert.ThrowsAsync<InvalidDataException>(act);
        Assert.Equal(1, primario.Requisicoes);
    }

    [Fact]
    public async Task Resposta_da_rede_sem_tamanho_declarado_acima_de_1_mb_falha_em_uma_tentativa()
    {
        // Arrange
        // Sem Content-Length, o corpo vai até a conexão fechar.
        await using var server = new ServidorSgsStub(
            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\n\r\n" +
            new string(' ', LimiteDeBytes + 1));
        using var services = CriarServicosComEndereco(server.Url);
        var provider = services.GetRequiredService<IIndexRateProvider>();

        // Act
        var act = () => provider.FetchAsync(IndexType.Cdi, new DateOnly(2025, 4, 16), new DateOnly(2025, 4, 17))
            .WaitAsync(LimiteDoTeste);

        // Assert
        await Assert.ThrowsAsync<InvalidDataException>(act);
        Assert.Equal(1, server.Requisicoes);
    }

    [Fact]
    public async Task Conexao_cortada_no_meio_do_corpo_e_pedida_de_novo()
    {
        // Arrange
        // A primeira resposta anuncia 100 bytes e fecha a conexão depois de um.
        await using var server = new ServidorSgsStub(
            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 100\r\nConnection: close\r\n\r\n[",
            $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {Json.Length}\r\nConnection: close\r\n\r\n{Json}");
        using var services = CriarServicosComEndereco(server.Url);
        var provider = services.GetRequiredService<IIndexRateProvider>();

        // Act
        var rates = await provider.FetchAsync(IndexType.Cdi, new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 27))
            .WaitAsync(LimiteDoTeste);

        // Assert
        Assert.Equal(new DateOnly(2026, 10, 26), Assert.Single(rates).ReferenceDate);
        Assert.Equal(2, server.Requisicoes);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task Cabecalhos_do_conteudo_sao_mantidos_depois_da_leitura(HttpStatusCode status)
    {
        // Arrange
        var content = new ByteArrayContent(Encoding.Latin1.GetBytes("""{"mensagem":"indisponível"}"""));
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json; charset=iso-8859-1");
        content.Headers.ContentLanguage.Add("pt-BR");
        using var client = CriarClienteComHandler(new RespostaFixaHandler(status, content));

        // Act
        using var response = await client.GetAsync("dados");

        // Assert
        Assert.Equal("application/json; charset=iso-8859-1", response.Content.Headers.ContentType!.ToString());
        Assert.Equal("pt-BR", Assert.Single(response.Content.Headers.ContentLanguage));
        Assert.Equal("""{"mensagem":"indisponível"}""", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Corpo_que_nao_e_json_vai_para_a_excecao_sem_caracteres_de_controle()
    {
        // Arrange
        // ESC, quebras de linha, separadores de linha e de parágrafo e dois caracteres de formatação.
        const string corpo = "antes\u001b\r\n\u2028\u2029\u202e\U000E0041depois";
        using var client = CriarClienteComHandler(new RespostasEmSequenciaHandler((HttpStatusCode.OK, corpo)));

        // Act
        var act = () => client.GetAsync("dados");

        // Assert
        var exception = await Assert.ThrowsAsync<HttpRequestException>(act);
        Assert.EndsWith("antes       depois", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", exception.Message, StringComparison.Ordinal);
        var texto = exception.ToString();
        Assert.DoesNotContain("\u001b", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("\u2028", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("\u202e", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Corpo_que_nao_e_json_mantem_os_acentos_na_excecao()
    {
        // Arrange
        const string corpo = "Serviço indisponível à tarde, atenção";
        using var client = CriarClienteComHandler(new RespostasEmSequenciaHandler((HttpStatusCode.OK, corpo)));

        // Act
        var act = () => client.GetAsync("dados");

        // Assert
        var exception = await Assert.ThrowsAsync<HttpRequestException>(act);
        Assert.EndsWith(corpo, exception.Message, StringComparison.Ordinal);
    }

    // JSON válido do tamanho pedido: um array vazio preenchido com espaços.
    private static byte[] JsonComTamanho(int bytes)
    {
        var body = new byte[bytes];
        Array.Fill(body, (byte)' ');
        body[0] = (byte)'[';
        body[^1] = (byte)']';
        return body;
    }

    private static ServiceProvider CriarServicosComEndereco(Uri endereco)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure("Host=sem-banco;Database=teste;Username=teste;Password=teste", endereco);
        services.Configure<HttpStandardResilienceOptions>("IIndexRateProvider-standard", options =>
        {
            options.Retry.Delay = TimeSpan.Zero;
            options.Retry.UseJitter = false;
        });

        return services.BuildServiceProvider();
    }

    // Cliente do SGS pelo registro de produção, apontado para o servidor local, com os limites do
    // handler de resiliência encurtados só aqui.
    private static ServiceProvider CriarServicosComServidor(SlowSgsServerStub server, TimeSpan limitePorTentativa)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure("Host=sem-banco;Database=teste;Username=teste;Password=teste", server.Url);
        services.Configure<HttpStandardResilienceOptions>("IIndexRateProvider-standard", options =>
        {
            options.AttemptTimeout.Timeout = limitePorTentativa;
            options.Retry.Delay = TimeSpan.Zero;
            options.Retry.UseJitter = false;
        });

        return services.BuildServiceProvider();
    }

    private static HttpClient CriarClienteComHandler(HttpMessageHandler interno)
    {
        var handler = new SgsNonJsonResponseHandler { InnerHandler = interno };
        return new HttpClient(handler) { BaseAddress = SgsIndexRateProvider.BaseAddress };
    }

    // Monta o cliente do SGS pelo registro de produção (AddInfrastructure), trocando só o handler
    // primário pelo stub e zerando o intervalo do retry para o teste não esperar.
    private static ServiceProvider CriarServicosComPipelineReal(HttpMessageHandler primario)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure("Host=sem-banco;Database=teste;Username=teste;Password=teste");
        services.AddHttpClient<IIndexRateProvider, SgsIndexRateProvider>()
            .ConfigurePrimaryHttpMessageHandler(() => primario);
        services.Configure<HttpStandardResilienceOptions>("IIndexRateProvider-standard", options =>
        {
            options.Retry.Delay = TimeSpan.Zero;
            options.Retry.UseJitter = false;
        });

        return services.BuildServiceProvider();
    }

    // Responde na ordem as respostas informadas; a última se repete se houver mais requisições.
    private sealed class RespostasEmSequenciaHandler : HttpMessageHandler
    {
        private readonly (HttpStatusCode Status, string Body)[] _responses;
        private int _requisicoes;

        public RespostasEmSequenciaHandler(params (HttpStatusCode Status, string Body)[] responses)
        {
            _responses = responses;
        }

        public int Requisicoes => _requisicoes;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var index = Math.Min(Interlocked.Increment(ref _requisicoes) - 1, _responses.Length - 1);
            var (status, body) = _responses[index];

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class RespostaFixaHandler(HttpStatusCode status, HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = content });
    }

    // Corpo enviado em blocos de 64 KB, com ou sem o tamanho declarado.
    private sealed class CorpoEmBlocosStub(byte[] body, bool comTamanhoDeclarado) : HttpContent
    {
        public int BlocosEnviados { get; private set; }

        public bool Descartado { get; private set; }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            foreach (var bloco in body.Chunk(65_536))
            {
                BlocosEnviados++;
                await stream.WriteAsync(bloco, cancellationToken);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = comTamanhoDeclarado ? body.Length : 0;
            return comTamanhoDeclarado;
        }

        protected override void Dispose(bool disposing)
        {
            Descartado = true;
            base.Dispose(disposing);
        }
    }

    // Servidor local que devolve a cada conexão a resposta crua informada, na ordem, e fecha; a última
    // se repete. Serve para o que um HttpContent não reproduz: conexão cortada e corpo sem tamanho.
    private sealed class ServidorSgsStub : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly string[] _responses;
        private readonly Task _accepting;
        private int _requisicoes;

        public ServidorSgsStub(params string[] responses)
        {
            _responses = responses;
            _listener.Start();
            _accepting = AcceptAsync();
        }

        public Uri Url => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/");

        public int Requisicoes => Volatile.Read(ref _requisicoes);

        public async ValueTask DisposeAsync()
        {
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
                    while (!string.IsNullOrEmpty(await reader.ReadLineAsync(_stop.Token)))
                    {
                    }

                    var index = Math.Min(Interlocked.Increment(ref _requisicoes) - 1, _responses.Length - 1);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(_responses[index]), _stop.Token);
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException)
                {
                    // O cliente desistiu da leitura ou o servidor está sendo encerrado.
                }
            }
        }
    }

    private sealed class CorpoSemFim : HttpContent
    {
        public bool Descartado { get; private set; }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken) =>
            Task.Delay(Timeout.Infinite, cancellationToken);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            Descartado = true;
            base.Dispose(disposing);
        }
    }
}
