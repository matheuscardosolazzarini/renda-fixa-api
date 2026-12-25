using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using FixedIncome.Api.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace FixedIncome.Api.Tests;

// RN-24. O cache é montado pelo mesmo registro da API, contra um servidor HTTP em loopback, com o
// relógio controlado pelo teste.
public sealed class SigningKeyCacheTests : IAsyncLifetime
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan OneTick = TimeSpan.FromTicks(1);
    private const int MaxResponseBytes = 64 * 1024;

    private readonly TestSigningKey _first = new("primeira");
    private readonly TestSigningKey _second = new("segunda");
    private readonly TimeProviderStub _time = new();
    private readonly LoggerProviderStub _log = new();
    private JwksServerStub _server = null!;
    private ServiceProvider _provider = null!;
    private SigningKeyCache _cache = null!;

    public async Task InitializeAsync()
    {
        _server = await JwksServerStub.StartAsync();
        _server.Publish(_first);
        _provider = BuildProvider(_server.Url);
        _cache = _provider.GetRequiredService<SigningKeyCache>();
    }

    public async Task DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _server.DisposeAsync();
    }

    [Fact]
    public async Task O_primeiro_pedido_busca_e_devolve_a_chave_que_confere_a_assinatura()
    {
        // Arrange
        var data = Encoding.ASCII.GetBytes("cabecalho.corpo");
        var signature = _first.Sign(data);

        // Act
        var status = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, status);
        var key = Assert.IsType<ECDsaSecurityKey>(_cache.GetCachedKey(_first.Kid));
        Assert.Equal(_first.Kid, key.KeyId);
        Assert.True(key.ECDsa.VerifyData(data, signature, HashAlgorithmName.SHA256));
        Assert.Equal(1, _server.RequestCount);
    }

    [Fact]
    public async Task O_cache_vale_ate_um_instante_antes_dos_5_minutos()
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _time.Advance(Lifetime - OneTick);

        // Act
        var status = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, status);
        Assert.Equal(1, _server.RequestCount);
    }

    [Fact]
    public async Task Aos_5_minutos_o_cache_vence_e_a_api_busca_de_novo()
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _time.Advance(Lifetime);

        // Act
        var status = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, status);
        Assert.Equal(2, _server.RequestCount);
    }

    [Fact]
    public async Task O_relogio_da_maquina_nao_vence_o_cache()
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _time.MoveWallClock(TimeSpan.FromDays(1));

        // Act
        await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(1, _server.RequestCount);
    }

    [Fact]
    public async Task Kid_desconhecido_antes_dos_5_segundos_nao_provoca_busca()
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _server.Publish(_first, _second);
        _time.Advance(Interval - OneTick);

        // Act
        var status = await _cache.ResolveAsync(_second.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Unknown, status);
        Assert.Null(_cache.GetCachedKey(_second.Kid));
        Assert.Equal(1, _server.RequestCount);
    }

    [Fact]
    public async Task Kid_desconhecido_aos_5_segundos_provoca_busca()
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _server.Publish(_first, _second);
        _time.Advance(Interval);

        // Act
        var status = await _cache.ResolveAsync(_second.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, status);
        Assert.Equal(2, _server.RequestCount);
    }

    [Fact]
    public async Task Cem_kids_inventados_dentro_do_intervalo_provocam_uma_busca()
    {
        // Arrange
        var statuses = new List<SigningKeyStatus>();

        // Act
        for (var i = 0; i < 100; i++)
        {
            statuses.Add(await _cache.ResolveAsync($"inventado-{i}"));
        }

        // Assert
        Assert.All(statuses, status => Assert.Equal(SigningKeyStatus.Unknown, status));
        Assert.Equal(1, _server.RequestCount);
    }

    [Fact]
    public async Task O_intervalo_e_contado_do_fim_da_busca()
    {
        // Arrange
        var release = HoldResponses(Jwks(_first));
        var slow = _cache.ResolveAsync(_first.Kid);
        await _server.WaitForRequestsAsync(1);
        _time.Advance(TimeSpan.FromSeconds(10));
        release.SetResult();
        await slow;

        // Act
        _time.Advance(Interval - OneTick);
        await _cache.ResolveAsync("inventado");
        var requestsBeforeTheInterval = _server.RequestCount;
        _time.Advance(OneTick);
        await _cache.ResolveAsync("inventado");

        // Assert
        Assert.Equal(1, requestsBeforeTheInterval);
        Assert.Equal(2, _server.RequestCount);
    }

    [Fact]
    public async Task Chave_trocada_o_kid_novo_passa_e_o_antigo_deixa_de_valer()
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _server.Publish(_second);
        _time.Advance(Interval);

        // Act
        var added = await _cache.ResolveAsync(_second.Kid);
        var removed = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, added);
        Assert.Equal(SigningKeyStatus.Unknown, removed);
    }

    [Fact]
    public async Task Pedidos_simultaneos_sem_chave_fazem_uma_busca_so()
    {
        // Arrange
        var release = HoldResponses(Jwks(_first));

        // Act
        var requests = Enumerable.Range(0, 8).Select(_ => _cache.ResolveAsync(_first.Kid)).ToList();
        await _server.WaitForRequestsAsync(1);
        var completedBeforeTheAnswer = requests.Count(request => request.IsCompleted);
        release.SetResult();
        var statuses = await Task.WhenAll(requests);

        // Assert
        Assert.Equal(0, completedBeforeTheAnswer);
        Assert.All(statuses, status => Assert.Equal(SigningKeyStatus.Known, status));
        Assert.Equal(1, _server.RequestCount);
    }

    [Fact]
    public async Task Cache_vencido_depois_de_busca_boa_ninguem_passa_com_a_chave_retirada()
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _time.Advance(Lifetime);
        var release = HoldResponses(Jwks(_second));

        // Act
        var one = _cache.ResolveAsync(_first.Kid);
        var other = _cache.ResolveAsync(_first.Kid);
        await _server.WaitForRequestsAsync(2);
        var completedBeforeTheAnswer = one.IsCompleted || other.IsCompleted;
        release.SetResult();
        var statuses = await Task.WhenAll(one, other);

        // Assert
        Assert.False(completedBeforeTheAnswer);
        Assert.All(statuses, status => Assert.Equal(SigningKeyStatus.Unknown, status));
        Assert.Equal(2, _server.RequestCount);
    }

    [Fact]
    public async Task Cache_vencido_com_o_jwks_fora_na_primeira_falha_todos_esperam_uma_busca_so()
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _time.Advance(Lifetime);
        var release = HoldResponses(string.Empty, StatusCodes.Status500InternalServerError);

        // Act
        var requests = Enumerable.Range(0, 5).Select(_ => _cache.ResolveAsync(_first.Kid)).ToList();
        await _server.WaitForRequestsAsync(2);
        var completedBeforeTheAnswer = requests.Count(request => request.IsCompleted);
        release.SetResult();
        var statuses = await Task.WhenAll(requests);

        // Assert
        Assert.Equal(0, completedBeforeTheAnswer);
        Assert.All(statuses, status => Assert.Equal(SigningKeyStatus.Known, status));
        Assert.Equal(2, _server.RequestCount);
    }

    [Fact]
    public async Task Depois_de_falhar_so_o_pedido_que_busca_espera_e_os_outros_seguem_com_o_cache()
    {
        // Arrange
        await FailOnExpiredCacheAsync();
        _time.Advance(Interval);
        var release = HoldResponses(string.Empty, StatusCodes.Status500InternalServerError);

        // Act
        var tester = _cache.ResolveAsync(_first.Kid);
        var follower = _cache.ResolveAsync(_first.Kid);
        var otherFollower = _cache.ResolveAsync(_first.Kid);
        await _server.WaitForRequestsAsync(3);
        var testerCompleted = tester.IsCompleted;
        var followersCompleted = follower.IsCompleted && otherFollower.IsCompleted;
        release.SetResult();
        var statuses = await Task.WhenAll(tester, follower, otherFollower);

        // Assert
        Assert.False(testerCompleted);
        Assert.True(followersCompleted);
        Assert.All(statuses, status => Assert.Equal(SigningKeyStatus.Known, status));
        Assert.Equal(3, _server.RequestCount);
    }

    [Fact]
    public async Task Depois_de_falhar_o_cache_vencido_nao_busca_antes_dos_5_segundos()
    {
        // Arrange
        await FailOnExpiredCacheAsync();
        _time.Advance(Interval - OneTick);

        // Act
        var status = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, status);
        Assert.Equal(2, _server.RequestCount);
    }

    [Fact]
    public async Task Quando_o_jwks_volta_sem_a_chave_ela_deixa_de_valer()
    {
        // Arrange
        await FailOnExpiredCacheAsync();
        _server.Publish(_second);
        _time.Advance(Interval);

        // Act
        var status = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Unknown, status);
        Assert.Equal(3, _server.RequestCount);
    }

    [Fact]
    public async Task Busca_que_falha_com_o_cache_novo_nao_afeta_a_chave_conhecida()
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _server.RespondWith(string.Empty, StatusCodes.Status500InternalServerError);
        _time.Advance(Interval);

        // Act
        var unknown = await _cache.ResolveAsync("inventado");
        var known = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Unavailable, unknown);
        Assert.Equal(SigningKeyStatus.Known, known);
        Assert.Equal(2, _server.RequestCount);
    }

    [Theory]
    [InlineData("conexao-derrubada")]
    [InlineData("status-500")]
    [InlineData("status-404")]
    [InlineData("status-201-com-jwks")]
    [InlineData("redirecionamento")]
    [InlineData("html")]
    [InlineData("corpo-vazio")]
    [InlineData("lista-vazia")]
    [InlineData("sem-a-lista")]
    [InlineData("lista-que-nao-e-lista")]
    [InlineData("chave-nula")]
    [InlineData("kid-repetido")]
    [InlineData("nenhuma-chave-aproveitavel")]
    [InlineData("charset-invalido-com-corpo-ruim")]
    [InlineData("grande-com-content-length")]
    [InlineData("grande-sem-content-length")]
    [InlineData("sem-resposta")]
    [InlineData("pingando")]
    public async Task Sem_nenhuma_chave_a_falha_deixa_indisponivel_com_uma_busca_so(string failure)
    {
        // Arrange
        Break(failure);

        // Act
        var statuses = new List<SigningKeyStatus>();
        for (var i = 0; i < 10; i++)
        {
            statuses.Add(await _cache.ResolveAsync(_first.Kid));
        }

        var requestsWhileBroken = _server.RequestCount;
        _server.Publish(_first);
        _time.Advance(Interval);
        var recovered = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.All(statuses, status => Assert.Equal(SigningKeyStatus.Unavailable, status));
        Assert.Equal(1, requestsWhileBroken);
        Assert.Equal(SigningKeyStatus.Known, recovered);
        Assert.Single(_log.Cache, entry => entry.Level == LogLevel.Warning);
        Assert.DoesNotContain(_log.Cache, entry => entry.Level >= LogLevel.Error);
    }

    [Theory]
    [InlineData("conexao-derrubada")]
    [InlineData("status-500")]
    [InlineData("redirecionamento")]
    [InlineData("html")]
    [InlineData("lista-vazia")]
    [InlineData("chave-nula")]
    [InlineData("kid-repetido")]
    [InlineData("nenhuma-chave-aproveitavel")]
    [InlineData("charset-invalido-com-corpo-ruim")]
    [InlineData("grande-com-content-length")]
    [InlineData("grande-sem-content-length")]
    [InlineData("sem-resposta")]
    [InlineData("pingando")]
    public async Task Com_a_chave_em_cache_a_falha_nao_muda_o_cache(string failure)
    {
        // Arrange
        await _cache.ResolveAsync(_first.Kid);
        _time.Advance(Lifetime);
        Break(failure);

        // Act
        var cached = await _cache.ResolveAsync(_first.Kid);
        var unknown = await _cache.ResolveAsync(_second.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, cached);
        Assert.Equal(SigningKeyStatus.Unavailable, unknown);
        Assert.Equal(2, _server.RequestCount);
    }

    [Fact]
    public async Task Servidor_fora_do_ar_deixa_indisponivel()
    {
        // Arrange
        var url = _server.Url;
        await _server.DisposeAsync();
        await using var provider = BuildProvider(url);
        var cache = provider.GetRequiredService<SigningKeyCache>();

        // Act
        var status = await cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Unavailable, status);
        Assert.Single(_log.Cache, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_busca_tem_prazo_de_3_segundos()
    {
        // Arrange
        Break("sem-resposta");
        var elapsed = Stopwatch.StartNew();

        // Act
        var status = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Unavailable, status);
        Assert.InRange(elapsed.Elapsed, TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(15));
    }

    [Theory]
    [InlineData(MaxResponseBytes, true, SigningKeyStatus.Known)]
    [InlineData(MaxResponseBytes, false, SigningKeyStatus.Known)]
    [InlineData(MaxResponseBytes + 1, true, SigningKeyStatus.Unavailable)]
    [InlineData(MaxResponseBytes + 1, false, SigningKeyStatus.Unavailable)]
    public async Task A_resposta_e_aceita_ate_64_KB(int size, bool withContentLength, SigningKeyStatus expected)
    {
        // Arrange
        // Espaço depois do JSON é válido: só o tamanho muda entre os casos.
        var body = Encoding.ASCII.GetBytes(Jwks(_first).PadRight(size));
        _server.Respond(async context =>
        {
            context.Response.ContentLength = withContentLength ? body.Length : null;
            await context.Response.Body.WriteAsync(body);
        });

        // Act
        var status = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(expected, status);
    }

    [Fact]
    public async Task Charset_invalido_no_content_type_nao_impede_a_leitura()
    {
        // Arrange
        _server.RespondWith(Jwks(_first), contentType: "application/json; charset=nao-existe");

        // Act
        var status = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, status);
        Assert.DoesNotContain(_log.Cache, entry => entry.Level >= LogLevel.Warning);
    }

    [Theory]
    [InlineData("kty-rsa")]
    [InlineData("crv-p384")]
    [InlineData("use-enc")]
    [InlineData("alg-rs256")]
    [InlineData("alg-es384")]
    [InlineData("kid-vazio")]
    [InlineData("sem-kid")]
    [InlineData("ponto-fora-da-curva")]
    [InlineData("x-curto")]
    [InlineData("x-ilegivel")]
    [InlineData("sem-x")]
    [InlineData("sem-y")]
    public async Task Chave_que_nao_serve_e_ignorada(string defect)
    {
        // Arrange
        var bad = Spoil(_second, defect);
        _server.RespondWith(JwksServerStub.Document(_first.Jwk(), bad));

        // Act
        var good = await _cache.ResolveAsync(_first.Kid);
        var ignored = await _cache.ResolveAsync(bad.GetValueOrDefault("kid") as string ?? string.Empty);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, good);
        Assert.Equal(SigningKeyStatus.Unknown, ignored);
    }

    [Theory]
    [InlineData("use")]
    [InlineData("alg")]
    public async Task Use_e_alg_podem_faltar(string field)
    {
        // Arrange
        var jwk = _first.Jwk();
        jwk.Remove(field);
        _server.RespondWith(JwksServerStub.Document(jwk));

        // Act
        var status = await _cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, status);
    }

    [Fact]
    public async Task Excecao_nao_prevista_conta_como_falha_vai_como_erro_e_nao_prende_a_busca()
    {
        // Arrange
        var factory = new FailingHttpClientFactoryStub();
        await using var provider = BuildProvider(_server.Url, factory);
        var cache = provider.GetRequiredService<SigningKeyCache>();

        // Act
        var first = await cache.ResolveAsync(_first.Kid);
        var withinInterval = await cache.ResolveAsync(_first.Kid);
        var attemptsWithinInterval = factory.Attempts;
        factory.Fail = false;
        _time.Advance(Interval);
        var recovered = await cache.ResolveAsync(_first.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Unavailable, first);
        Assert.Equal(SigningKeyStatus.Unavailable, withinInterval);
        Assert.Equal(1, attemptsWithinInterval);
        Assert.Equal(SigningKeyStatus.Known, recovered);
        var error = Assert.Single(_log.Cache, entry => entry.Level == LogLevel.Error);
        Assert.IsType<InvalidTimeZoneException>(error.Exception);
    }

    [Fact]
    public async Task Quem_comecou_a_busca_desiste_e_os_outros_recebem_a_resposta()
    {
        // Arrange
        var release = HoldResponses(Jwks(_first));
        using var starterGaveUp = new CancellationTokenSource();
        var starter = _cache.ResolveAsync(_first.Kid, starterGaveUp.Token);
        var waiter = _cache.ResolveAsync(_first.Kid);
        await _server.WaitForRequestsAsync(1);

        // Act
        await starterGaveUp.CancelAsync();
        release.SetResult();
        var status = await waiter;
        await starter;

        // Assert
        Assert.Equal(SigningKeyStatus.Known, status);
        Assert.Equal(1, _server.RequestCount);
    }

    [Fact]
    public async Task Quem_desiste_esperando_fica_indisponivel_sem_log_de_erro_e_sem_liberar_a_busca()
    {
        // Arrange
        var release = HoldResponses(Jwks(_first));
        using var waiterGaveUp = new CancellationTokenSource();
        var starter = _cache.ResolveAsync(_first.Kid);
        var waiter = _cache.ResolveAsync(_first.Kid, waiterGaveUp.Token);
        await _server.WaitForRequestsAsync(1);

        // Act
        await waiterGaveUp.CancelAsync();
        var abandoned = await waiter.WaitAsync(TimeSpan.FromSeconds(2));
        var later = _cache.ResolveAsync(_first.Kid);
        var laterCompletedBeforeTheAnswer = later.IsCompleted;
        release.SetResult();
        await Task.WhenAll(starter, later);

        // Assert
        Assert.Equal(SigningKeyStatus.Unavailable, abandoned);
        Assert.False(laterCompletedBeforeTheAnswer);
        Assert.Equal(1, _server.RequestCount);
        Assert.DoesNotContain(_log.Cache, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task A_busca_que_deu_certo_vai_para_o_log_com_a_quantidade_de_chaves()
    {
        // Arrange
        _server.Publish(_first, _second);

        // Act
        await _cache.ResolveAsync(_first.Kid);

        // Assert
        var entry = Assert.Single(_log.Cache);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("2", entry.Message);
    }

    [Fact]
    public async Task O_kid_recusado_nao_vai_para_o_log()
    {
        // Arrange
        const string kid = "marcador-do-teste\nfail: linha falsa";
        await _cache.ResolveAsync(_first.Kid);
        _time.Advance(Interval);

        // Act
        await _cache.ResolveAsync(kid);
        _server.RespondWith(string.Empty, StatusCodes.Status500InternalServerError);
        _time.Advance(Interval);
        await _cache.ResolveAsync(kid);

        // Assert
        Assert.NotEmpty(_log.All);
        Assert.DoesNotContain(_log.All, entry => entry.Message.Contains("marcador-do-teste"));
    }

    [Fact]
    public async Task A_leitura_do_estado_atual_nao_busca_e_so_devolve_o_que_esta_no_cache()
    {
        // Act
        var before = _cache.GetCachedKey(_first.Kid);
        var requestsBefore = _server.RequestCount;
        await _cache.ResolveAsync(_first.Kid);
        var after = _cache.GetCachedKey(_first.Kid);
        var unknown = _cache.GetCachedKey(_second.Kid);

        // Assert
        Assert.Null(before);
        Assert.Equal(0, requestsBefore);
        Assert.Equal(_first.Kid, after?.KeyId);
        Assert.Null(unknown);
        Assert.Equal(1, _server.RequestCount);
    }

    private ServiceProvider BuildProvider(string jwksUrl, IHttpClientFactory? factory = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:JwksUrl"] = jwksUrl })
            .Build());
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(_log));
        services.AddSingleton<TimeProvider>(_time);
        services.AddSigningKeyCache();
        if (factory is not null)
        {
            services.AddSingleton(factory);
        }

        return services.BuildServiceProvider();
    }

    private static string Jwks(params TestSigningKey[] keys) =>
        JwksServerStub.Document(keys.Select(key => (object)key.Jwk()).ToArray());

    // As respostas ficam paradas até o teste liberar, para observar quem espera por elas.
    private TaskCompletionSource HoldResponses(string body, int status = StatusCodes.Status200OK)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.Respond(async context =>
        {
            await release.Task;
            await JwksServerStub.WriteAsync(context, body, status);
        });

        return release;
    }

    private async Task FailOnExpiredCacheAsync()
    {
        await _cache.ResolveAsync(_first.Kid);
        _time.Advance(Lifetime);
        _server.RespondWith(string.Empty, StatusCodes.Status500InternalServerError);
        await _cache.ResolveAsync(_first.Kid);
    }

    // Toda falha que traz chaves usa a primeira ou a segunda: se fosse aceita, o teste veria.
    private void Break(string failure)
    {
        var good = Jwks(_first, _second);

        switch (failure)
        {
            case "conexao-derrubada":
                _server.Respond(context =>
                {
                    context.Abort();
                    return Task.CompletedTask;
                });
                break;
            case "status-500":
                _server.RespondWith(good, StatusCodes.Status500InternalServerError);
                break;
            case "status-404":
                _server.RespondWith(good, StatusCodes.Status404NotFound);
                break;
            case "status-201-com-jwks":
                _server.RespondWith(good, StatusCodes.Status201Created);
                break;
            case "redirecionamento":
                _server.Respond(context =>
                {
                    if (context.Request.Query.ContainsKey("seguido"))
                    {
                        return JwksServerStub.WriteAsync(context, good);
                    }

                    context.Response.Redirect("/outro?seguido=1");
                    return Task.CompletedTask;
                });
                break;
            case "html":
                _server.RespondWith("<html><body>Login</body></html>", contentType: "text/html");
                break;
            case "corpo-vazio":
                _server.RespondWith(string.Empty);
                break;
            case "lista-vazia":
                _server.RespondWith("""{"keys":[]}""");
                break;
            case "sem-a-lista":
                _server.RespondWith("""{"error":"x"}""");
                break;
            case "lista-que-nao-e-lista":
                _server.RespondWith("""{"keys":1}""");
                break;
            case "chave-nula":
                _server.RespondWith("""{"keys":[null]}""");
                break;
            case "kid-repetido":
                var repeated = _second.Jwk();
                repeated["kid"] = _first.Kid;
                _server.RespondWith(JwksServerStub.Document(_first.Jwk(), repeated));
                break;
            case "nenhuma-chave-aproveitavel":
                _server.RespondWith(JwksServerStub.Document(Spoil(_first, "use-enc"), Spoil(_second, "kty-rsa")));
                break;
            case "charset-invalido-com-corpo-ruim":
                _server.RespondWith("""{"keys":[null]}""", contentType: "application/json; charset=nao-existe");
                break;
            case "grande-com-content-length":
                _server.RespondWith(good.PadRight(MaxResponseBytes + 1));
                break;
            case "grande-sem-content-length":
                _server.Respond(context => context.Response.WriteAsync(good.PadRight(MaxResponseBytes + 1)));
                break;
            case "sem-resposta":
                _server.Respond(context => Task.Delay(Timeout.Infinite, context.RequestAborted));
                break;
            case "pingando":
                _server.Respond(async context =>
                {
                    // Os cabeçalhos saem na hora, e o corpo nunca termina: o prazo cobre o corpo.
                    while (!context.RequestAborted.IsCancellationRequested)
                    {
                        await context.Response.WriteAsync(" ", context.RequestAborted);
                        await context.Response.Body.FlushAsync(context.RequestAborted);
                        await Task.Delay(100, context.RequestAborted);
                    }
                });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(failure), failure, null);
        }
    }

    private static Dictionary<string, object?> Spoil(TestSigningKey key, string defect)
    {
        var jwk = key.Jwk();

        switch (defect)
        {
            case "kty-rsa":
                jwk["kty"] = "RSA";
                break;
            case "crv-p384":
                jwk["crv"] = "P-384";
                break;
            case "use-enc":
                jwk["use"] = "enc";
                break;
            case "alg-rs256":
                jwk["alg"] = "RS256";
                break;
            case "alg-es384":
                jwk["alg"] = "ES384";
                break;
            case "kid-vazio":
                jwk["kid"] = string.Empty;
                break;
            case "sem-kid":
                jwk.Remove("kid");
                break;
            case "ponto-fora-da-curva":
                var y = Base64UrlEncoder.DecodeBytes((string)jwk["y"]!);
                y[^1] ^= 1;
                jwk["y"] = Base64UrlEncoder.Encode(y);
                break;
            case "x-curto":
                jwk["x"] = Base64UrlEncoder.Encode(Base64UrlEncoder.DecodeBytes((string)jwk["x"]!)[..31]);
                break;
            case "x-ilegivel":
                jwk["x"] = "!!!";
                break;
            case "sem-x":
                jwk.Remove("x");
                break;
            case "sem-y":
                jwk.Remove("y");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect), defect, null);
        }

        return jwk;
    }

    private sealed class TimeProviderStub : TimeProvider
    {
        private long _timestamp = TimeSpan.TicksPerDay;
        private DateTimeOffset _utcNow = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan time)
        {
            Interlocked.Add(ref _timestamp, time.Ticks);
            _utcNow += time;
        }

        public void MoveWallClock(TimeSpan time) => _utcNow += time;
    }

    private sealed class LoggerProviderStub : ILoggerProvider
    {
        private readonly ConcurrentQueue<(string Category, LogLevel Level, string Message, Exception? Exception)>
            _entries = new();

        public IReadOnlyList<(string Category, LogLevel Level, string Message, Exception? Exception)> All =>
            _entries.ToArray();

        public IReadOnlyList<(string Category, LogLevel Level, string Message, Exception? Exception)> Cache =>
            _entries.Where(entry => entry.Category == typeof(SigningKeyCache).FullName).ToArray();

        public ILogger CreateLogger(string categoryName) => new CategoryLoggerStub(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class CategoryLoggerStub(LoggerProviderStub owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                owner._entries.Enqueue((category, logLevel, formatter(state, exception), exception));
        }
    }

    private sealed class FailingHttpClientFactoryStub : IHttpClientFactory
    {
        public bool Fail { get; set; } = true;

        public int Attempts { get; private set; }

        public HttpClient CreateClient(string name)
        {
            Attempts++;

            return Fail ? throw new InvalidTimeZoneException("defeito não previsto") : new HttpClient();
        }
    }
}
