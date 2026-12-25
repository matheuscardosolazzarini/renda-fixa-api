using System.Collections.Concurrent;
using System.Net;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FixedIncome.Api.Tests;

// O aviso do 401 por configuração: aponta Auth:Issuer ou Auth:Audience, e nada do token (RN-23). O coletor
// segue os níveis do appsettings: vê o mesmo log que quem opera a API.
[Collection("PostgreSQL")]
public class TokenRefusalLogTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private readonly LogCollectorStub _logs = new();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.ConfigureLogging(logging => logging.AddProvider(_logs));

    [Theory]
    [InlineData("outro-iss", "Auth:Issuer")]
    [InlineData("sem-iss", "Auth:Issuer")]
    [InlineData("outro-aud", "Auth:Audience")]
    [InlineData("aud-em-lista-sem-a-certa", "Auth:Audience")]
    [InlineData("sem-aud", "Auth:Audience")]
    // Com as duas erradas, o aviso é um só, o da audiência, que a biblioteca confere primeiro.
    [InlineData("outro-iss outro-aud", "Auth:Audience")]
    public async Task Recusa_pelo_emissor_ou_pela_audiencia_avisa_uma_vez_qual_configuracao_conferir(
        string defects, string setting)
    {
        // Arrange
        var token = BuildToken(defects);

        // Act
        using var response = await SendAsync(token);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var warning = Assert.Single(_logs.ApiWarnings);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Equal(setting, Assert.Single(new[] { "Auth:Issuer", "Auth:Audience" }, warning.Text.Contains));
    }

    [Theory]
    [InlineData("bom", HttpStatusCode.OK)]
    [InlineData("vencido", HttpStatusCode.Unauthorized)]
    [InlineData("vencido outro-iss", HttpStatusCode.Unauthorized)]
    [InlineData("vencido outro-aud", HttpStatusCode.Unauthorized)]
    [InlineData("outra-chave", HttpStatusCode.Unauthorized)]
    [InlineData("outra-chave outro-iss", HttpStatusCode.Unauthorized)]
    [InlineData("outra-chave outro-aud", HttpStatusCode.Unauthorized)]
    [InlineData("kid-desconhecido outro-iss", HttpStatusCode.Unauthorized)]
    [InlineData("sem-kid outro-iss", HttpStatusCode.Unauthorized)]
    [InlineData("sem-assinatura outro-iss", HttpStatusCode.Unauthorized)]
    [InlineData("typ-jwt", HttpStatusCode.Unauthorized)]
    [InlineData("sem-sub", HttpStatusCode.Unauthorized)]
    [InlineData("malformado", HttpStatusCode.Unauthorized)]
    public async Task Token_aceito_ou_recusado_por_outro_motivo_nao_gera_aviso(
        string defects, HttpStatusCode expected)
    {
        // Arrange
        var token = BuildToken(defects);

        // Act
        using var response = await SendAsync(token);

        // Assert
        Assert.Equal(expected, response.StatusCode);
        // O coletor está ligado de verdade: o log da partida chegou a ele.
        Assert.NotEmpty(_logs.Entries);
        Assert.Empty(_logs.ApiWarnings);
    }

    // A chave pode sair do cache entre a busca e a conferência. Sem ela não há assinatura conferida, e a
    // recusa não pode ser pelo emissor nem pela audiência, que gerariam aviso para um token forjado.
    [Theory]
    [InlineData("outra-chave outro-iss")]
    [InlineData("outra-chave outro-aud")]
    public async Task Sem_a_chave_no_cache_a_recusa_e_pela_chave_e_nao_pelo_emissor_ou_pela_audiencia(string defects)
    {
        // Arrange
        // Nenhum pedido foi feito, então o cache desta API está vazio.
        var options = Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        // Act
        var result = await Assert.Single(options.TokenHandlers)
            .ValidateTokenAsync(BuildToken(defects), options.TokenValidationParameters);

        // Assert
        Assert.False(result.IsValid);
        Assert.IsType<SecurityTokenSignatureKeyNotFoundException>(result.Exception);
    }

    [Theory]
    [InlineData("outro-iss")]
    [InlineData("outro-aud")]
    public async Task O_aviso_nao_leva_nada_do_token_nem_a_excecao_da_biblioteca(string defect)
    {
        // Arrange
        var token = BuildToken(defect);

        // Act
        using var response = await SendAsync(token);

        // Assert
        Assert.Null(Assert.Single(_logs.ApiWarnings).Exception);
        string[] forbidden =
        [
            .. token.Split('.'), TestIdentityProvider.Key.Kid, TestIdentityProvider.AccountId.ToString(),
            "MARCADOR", "IDX1", "SecurityToken"
        ];
        foreach (var piece in forbidden)
        {
            Assert.DoesNotContain(_logs.Entries, entry => entry.Text.Contains(piece));
        }
    }

    [Theory]
    [InlineData("outro-iss")]
    [InlineData("outro-aud")]
    public async Task A_resposta_da_recusa_com_aviso_e_igual_a_da_recusa_sem_aviso(string defect)
    {
        // Arrange
        var misconfigured = BuildToken(defect);
        var forged = BuildToken("outra-chave");

        // Act
        using var warned = await SendAsync(misconfigured);
        using var silent = await SendAsync(forged);

        // Assert
        Assert.Single(_logs.ApiWarnings);
        Assert.Equal(HttpStatusCode.Unauthorized, warned.StatusCode);
        Assert.Equal(await DescribeAsync(silent), await DescribeAsync(warned));
    }

    // Os defeitos vêm separados por espaço, e cada um muda um campo de um token válido.
    private static string BuildToken(string defects)
    {
        var names = defects.Split(' ');
        // Mesmo kid, outra chave: é o token que um estranho consegue montar.
        var key = names.Contains("outra-chave")
            ? new TestSigningKey(TestIdentityProvider.Key.Kid)
            : TestIdentityProvider.Key;
        var token = new TestToken(key, TestIdentityProvider.AccountId);
        token.Payload["jti"] = "MARCADOR-DO-CORPO";

        foreach (var name in names)
        {
            switch (name)
            {
                case "bom" or "outra-chave":
                    break;
                case "outro-iss":
                    token.Payload["iss"] = "MARCADOR-DO-EMISSOR";
                    break;
                case "sem-iss":
                    token.Payload.Remove("iss");
                    break;
                case "outro-aud":
                    token.Payload["aud"] = "MARCADOR-DA-AUDIENCIA";
                    break;
                case "aud-em-lista-sem-a-certa":
                    token.Payload["aud"] = new[] { "outra-api", "mais-outra" };
                    break;
                case "sem-aud":
                    token.Payload.Remove("aud");
                    break;
                case "vencido":
                    token.Payload["exp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60;
                    break;
                case "kid-desconhecido":
                    token.Header["kid"] = "kid-que-ninguem-publicou";
                    break;
                case "sem-kid":
                    token.Header.Remove("kid");
                    break;
                case "typ-jwt":
                    token.Header["typ"] = "JWT";
                    break;
                case "sem-sub":
                    token.Payload.Remove("sub");
                    break;
                case "sem-assinatura":
                    token.Header["alg"] = "none";
                    break;
                case "malformado":
                    return "a.b.c";
                default:
                    throw new ArgumentOutOfRangeException(nameof(defects), name, null);
            }
        }

        var text = token.Encode();

        return names.Contains("sem-assinatura") ? text[..(text.LastIndexOf('.') + 1)] : text;
    }

    private async Task<HttpResponseMessage> SendAsync(string token)
    {
        using var client = CreateAnonymousClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {token}");

        return await client.GetAsync("/api/assets");
    }

    // Status, cabeçalhos (menos Date, que muda sozinho) e corpo.
    private static async Task<string> DescribeAsync(HttpResponseMessage response)
    {
        var headers = response.Headers.Concat(response.Content.Headers)
            .Where(header => header.Key != "Date")
            .OrderBy(header => header.Key, StringComparer.Ordinal)
            .Select(header => $"{header.Key}: {string.Join(", ", header.Value)}");

        return $"{(int)response.StatusCode}\n{string.Join('\n', headers)}\n{await response.Content.ReadAsStringAsync()}";
    }

    private sealed record LogEntry(string Category, LogLevel Level, string Text, Exception? Exception);

    private sealed class LogCollectorStub : ILoggerProvider
    {
        private readonly ConcurrentQueue<LogEntry> _entries = new();

        public IReadOnlyCollection<LogEntry> Entries => _entries.ToArray();

        // Só o que a própria API escreve: a biblioteca tem avisos dela na partida.
        public IReadOnlyCollection<LogEntry> ApiWarnings => Entries
            .Where(entry => entry.Level >= LogLevel.Warning && entry.Category.StartsWith("FixedIncome"))
            .ToArray();

        public ILogger CreateLogger(string categoryName) => new CategoryLogger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class CategoryLogger(LogCollectorStub owner, string category) : ILogger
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
                owner._entries.Enqueue(
                    new LogEntry(category, logLevel, $"{formatter(state, exception)} {values} {exception}", exception));
            }
        }
    }
}
