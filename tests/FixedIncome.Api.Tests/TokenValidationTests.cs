using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace FixedIncome.Api.Tests;

// RN-23, linha a linha da tabela de token da spec da F18. Cada recusa tem ao lado um token válido que
// difere só no campo testado.
[Collection("PostgreSQL")]
public class TokenValidationTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string Unauthorized =
        """{"statusCode":401,"success":false,"message":"Entre na sua conta para continuar.","data":null,"fields":[]}""";

    private readonly ErrorLogCollectorStub _errors = new();
    private readonly AuthorizationCounterStub _received = new();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.ConfigureLogging(logging => logging.AddProvider(_errors));

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<IStartupFilter>(_received);

    [Theory]
    [InlineData("assinatura-alterada")]
    [InlineData("corpo-alterado")]
    [InlineData("vencido-ha-1-segundo")]
    [InlineData("sem-exp")]
    [InlineData("outro-iss")]
    [InlineData("outro-aud")]
    [InlineData("aud-em-lista-sem-a-certa")]
    [InlineData("sem-iss")]
    [InlineData("sem-aud")]
    [InlineData("typ-jwt")]
    [InlineData("typ-em-maiusculas")]
    [InlineData("typ-com-application")]
    [InlineData("sem-typ")]
    [InlineData("sem-kid")]
    [InlineData("alg-none")]
    [InlineData("alg-hs256-com-a-chave-publica")]
    [InlineData("alg-es384")]
    [InlineData("sub-texto")]
    [InlineData("sub-guid-vazio")]
    [InlineData("sub-entre-chaves")]
    [InlineData("sub-sem-hifens")]
    [InlineData("sub-vazio")]
    [InlineData("sem-sub")]
    [InlineData("sub-numero")]
    [InlineData("sub-lista-de-um")]
    [InlineData("sub-lista-de-dois")]
    [InlineData("sub-repetido")]
    [InlineData("sub-em-maiusculas")]
    [InlineData("sub-tambem-em-maiusculas")]
    public async Task Token_que_nao_vale_da_401_sem_motivo_e_o_mesmo_sem_o_defeito_da_200(string defect)
    {
        // Arrange
        var valid = NewToken().Encode();
        var invalid = Spoil(defect);
        using var client = CreateAnonymousClient();

        // Act
        using var accepted = await client.SendAsync(Request($"Bearer {valid}"));
        using var refused = await client.SendAsync(Request($"Bearer {invalid}"));

        // Assert
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await AssertUnauthorizedAsync(refused);
    }

    [Fact]
    public async Task Audiencia_em_lista_que_contem_a_certa_e_aceita()
    {
        // Arrange
        var token = NewToken();
        token.Payload["aud"] = new[] { "outra-api", TestIdentityProvider.Audience };
        using var client = CreateAnonymousClient();

        // Act
        using var response = await client.SendAsync(Request($"Bearer {token.Encode()}"));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Bearer")]
    [InlineData("Bearer    ")]
    [InlineData("Basic ZGVtbzpkZW1v")]
    [InlineData("Bearer abc")]
    [InlineData("Bearer a.b.c")]
    [InlineData("Bearer a.b.c.d.e")]
    [InlineData("lixo-de-8-kb")]
    [InlineData("token-sem-o-esquema")]
    public async Task Sem_token_ou_com_texto_que_nao_e_jwt_da_401_sem_excecao(string? authorization)
    {
        // Arrange
        var header = authorization switch
        {
            "lixo-de-8-kb" => "Bearer " + new string('x', 8 * 1024),
            "token-sem-o-esquema" => NewToken().Encode(),
            _ => authorization
        };
        using var client = CreateAnonymousClient();

        // Act
        using var response = await client.SendAsync(Request(header));

        // Assert
        await AssertUnauthorizedAsync(response);
        Assert.Empty(_errors.Entries);
    }

    [Theory]
    [InlineData("bom", "bom")]
    [InlineData("basic", "bom")]
    [InlineData("bom", "basic")]
    public async Task Mais_de_um_cabecalho_authorization_da_401_sem_erro_no_log(string first, string second)
    {
        // Arrange
        var bearer = $"Bearer {NewToken().Encode()}";
        var values = new[] { first, second }.Select(kind => kind == "bom" ? bearer : "Basic ZGVtbzpkZW1v");
        using var client = CreateAnonymousClient();
        using var request = Request(null);
        request.Headers.TryAddWithoutValidation("Authorization", values);

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        // Chegaram dois valores ao servidor, e não um só ou os dois já juntados.
        Assert.Equal(2, _received.Count);
        await AssertUnauthorizedAsync(response);
        Assert.Empty(_errors.Entries);
    }

    [Theory]
    [InlineData("bearer ", "")]
    [InlineData("BEARER ", "")]
    [InlineData("Bearer    ", "   ")]
    public async Task Esquema_em_outra_grafia_e_espacos_em_volta_do_token_sao_aceitos_com_o_cache_vazio(
        string prefix, string suffix)
    {
        // Arrange
        using var client = CreateAnonymousClient();

        // Act
        using var response = await client.SendAsync(Request($"{prefix}{NewToken().Encode()}{suffix}"));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static TestToken NewToken() => new(TestIdentityProvider.Key, TestIdentityProvider.AccountId);

    private static HttpRequestMessage Request(string? authorization)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/assets");
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        return request;
    }

    private static async Task AssertUnauthorizedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(Unauthorized, await response.Content.ReadAsStringAsync());
        // Sem error nem error_description: o motivo da recusa não sai.
        Assert.Equal("Bearer", Assert.Single(response.Headers.GetValues("WWW-Authenticate")));
    }

    private static string Spoil(string defect)
    {
        var token = NewToken();
        var account = TestIdentityProvider.AccountId;

        switch (defect)
        {
            case "assinatura-alterada":
                var parts = token.Encode().Split('.');
                var signature = Base64UrlEncoder.DecodeBytes(parts[2]);
                signature[0] ^= 1;
                return $"{parts[0]}.{parts[1]}.{Base64UrlEncoder.Encode(signature)}";
            case "corpo-alterado":
                var signed = token.Encode().Split('.');
                token.Payload["sub"] = Guid.NewGuid().ToString();
                return $"{signed[0]}.{TestToken.Segment(JsonSerializer.Serialize(token.Payload))}.{signed[2]}";
            case "vencido-ha-1-segundo":
                token.Payload["exp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1;
                break;
            case "sem-exp":
                token.Payload.Remove("exp");
                break;
            case "outro-iss":
                token.Payload["iss"] = "outro-emissor";
                break;
            case "outro-aud":
                token.Payload["aud"] = "outra-api";
                break;
            case "aud-em-lista-sem-a-certa":
                token.Payload["aud"] = new[] { "outra-api", "mais-outra" };
                break;
            case "sem-iss":
                token.Payload.Remove("iss");
                break;
            case "sem-aud":
                token.Payload.Remove("aud");
                break;
            case "typ-jwt":
                token.Header["typ"] = "JWT";
                break;
            case "typ-em-maiusculas":
                token.Header["typ"] = "AT+JWT";
                break;
            case "typ-com-application":
                token.Header["typ"] = "application/at+jwt";
                break;
            case "sem-typ":
                token.Header.Remove("typ");
                break;
            case "sem-kid":
                token.Header.Remove("kid");
                break;
            case "alg-none":
                token.Header["alg"] = "none";
                var unsigned = token.Encode().Split('.');
                return $"{unsigned[0]}.{unsigned[1]}.";
            case "alg-hs256-com-a-chave-publica":
                token.Header["alg"] = "HS256";
                var input = token.Encode().Split('.')[..2];
                var secret = JsonSerializer.SerializeToUtf8Bytes(TestIdentityProvider.Key.Jwk());
                var mac = HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes(string.Join('.', input)));
                return $"{input[0]}.{input[1]}.{Base64UrlEncoder.Encode(mac)}";
            case "alg-es384":
                // Assinatura válida de ES384 com a mesma chave: só a lista de algoritmos a recusa.
                token.Header["alg"] = "ES384";
                var es384 = token.Encode().Split('.')[..2];
                var es384Signature = TestIdentityProvider.Key.Sign(
                    Encoding.ASCII.GetBytes(string.Join('.', es384)), HashAlgorithmName.SHA384);
                return $"{es384[0]}.{es384[1]}.{Base64UrlEncoder.Encode(es384Signature)}";
            case "sub-texto":
                token.Payload["sub"] = "abc";
                break;
            case "sub-guid-vazio":
                token.Payload["sub"] = Guid.Empty.ToString();
                break;
            case "sub-entre-chaves":
                token.Payload["sub"] = account.ToString("B");
                break;
            case "sub-sem-hifens":
                token.Payload["sub"] = account.ToString("N");
                break;
            case "sub-vazio":
                token.Payload["sub"] = string.Empty;
                break;
            case "sem-sub":
                token.Payload.Remove("sub");
                break;
            case "sub-numero":
                token.Payload["sub"] = 42;
                break;
            case "sub-lista-de-dois":
                token.Payload["sub"] = new[] { account.ToString(), Guid.NewGuid().ToString() };
                break;
            case "sub-lista-de-um":
                token.Payload["sub"] = new[] { account.ToString() };
                break;
            case "sub-repetido":
                var json = JsonSerializer.Serialize(token.Payload);
                return token.Encode($"{json[..^1]},\"sub\":\"{Guid.NewGuid()}\"}}");
            case "sub-em-maiusculas":
                token.Payload.Remove("sub");
                token.Payload["SUB"] = account.ToString();
                break;
            case "sub-tambem-em-maiusculas":
                token.Payload["SUB"] = Guid.NewGuid().ToString();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect), defect, null);
        }

        return token.Encode();
    }

    // Conta, antes do pipeline da API, quantos valores de Authorization o servidor recebeu.
    private sealed class AuthorizationCounterStub : IStartupFilter
    {
        public int Count { get; private set; }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                Count = context.Request.Headers.Authorization.Count;
                return following(context);
            });
            next(app);
        };
    }

    private sealed class ErrorLogCollectorStub : ILoggerProvider, ILogger
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _entries = new();

        public IReadOnlyCollection<string> Entries => _entries.ToArray();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                _entries.Enqueue($"{formatter(state, exception)} {exception}");
            }
        }

        public void Dispose()
        {
        }
    }
}

// RN-23: o token nunca vai para o log, nem com todos os níveis ligados.
[Collection("PostgreSQL")]
public class TokenLogTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private readonly TraceLogCollectorStub _logs = new();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.ConfigureLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Trace);
            // Regra própria do provedor: os níveis do appsettings não valem para ele.
            logging.AddFilter<TraceLogCollectorStub>(null, LogLevel.Trace);
            logging.AddProvider(_logs);
        });

    [Theory]
    [InlineData("bom", HttpStatusCode.OK)]
    [InlineData("vencido", HttpStatusCode.Unauthorized)]
    [InlineData("corpo-alterado", HttpStatusCode.Unauthorized)]
    [InlineData("assinatura-alterada", HttpStatusCode.Unauthorized)]
    [InlineData("kid-desconhecido", HttpStatusCode.Unauthorized)]
    public async Task Nenhum_pedaco_do_token_aparece_no_log(string tokenCase, HttpStatusCode expected)
    {
        // Arrange
        var token = new TestToken(TestIdentityProvider.Key, TestIdentityProvider.AccountId);
        token.Payload["jti"] = "MARCADOR-DO-CORPO";
        if (tokenCase == "vencido")
        {
            token.Payload["exp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60;
        }

        if (tokenCase == "kid-desconhecido")
        {
            token.Header["kid"] = "MARCADOR-DO-KID\nfail: linha falsa";
        }

        var text = token.Encode();
        var parts = text.Split('.');
        if (tokenCase == "corpo-alterado")
        {
            token.Payload["jti"] = "MARCADOR-DO-CORPO-ALTERADO";
            parts[1] = TestToken.Segment(JsonSerializer.Serialize(token.Payload));
        }

        if (tokenCase == "assinatura-alterada")
        {
            var signature = Base64UrlEncoder.DecodeBytes(parts[2]);
            signature[0] ^= 1;
            parts[2] = Base64UrlEncoder.Encode(signature);
        }

        using var client = CreateAnonymousClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {string.Join('.', parts)}");

        // Act
        using var response = await client.GetAsync("/api/assets");

        // Assert
        Assert.Equal(expected, response.StatusCode);
        // A captura está ligada de verdade: há linha de Trace ou Debug e o registro da autenticação.
        Assert.Contains(_logs.Entries, entry => entry.Level <= LogLevel.Debug);
        Assert.Contains(_logs.Entries, entry => entry.Category.StartsWith("Microsoft.AspNetCore.Authentication"));
        foreach (var piece in parts.Append("MARCADOR-DO-CORPO").Append("MARCADOR-DO-KID").Append("linha falsa"))
        {
            Assert.DoesNotContain(_logs.Entries, entry => entry.Text.Contains(piece));
        }
    }

    private sealed class TraceLogCollectorStub : ILoggerProvider
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<(string Category, LogLevel Level, string Text)>
            _entries = new();

        public IReadOnlyCollection<(string Category, LogLevel Level, string Text)> Entries => _entries.ToArray();

        public ILogger CreateLogger(string categoryName) => new CategoryLogger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class CategoryLogger(TraceLogCollectorStub owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                // Também os valores estruturados, que um provedor de log em JSON gravaria à parte.
                var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                    ? string.Join(' ', pairs.Select(pair => pair.Value?.ToString()))
                    : string.Empty;
                owner._entries.Enqueue((category, logLevel, $"{formatter(state, exception)} {values} {exception}"));
            }
        }
    }
}
