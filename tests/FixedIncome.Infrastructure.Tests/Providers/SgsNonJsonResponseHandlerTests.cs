using System.Net;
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
