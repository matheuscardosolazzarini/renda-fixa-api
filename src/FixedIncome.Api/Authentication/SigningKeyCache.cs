using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace FixedIncome.Api.Authentication;

// RN-24. O ConfigurationManager da biblioteca não serve: não separa "token ruim" de "não consigo
// saber" e continua aceitando a chave retirada do JWKS. Aqui só se buscam e guardam chaves; a
// criptografia e a conferência do token continuam na biblioteca.
public sealed class SigningKeyCache(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<SigningKeyCache> logger)
{
    // Constantes decididas com a RN-24, e não configuração.
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(3);
    internal const int MaxResponseBytes = 64 * 1024;

    private readonly SemaphoreSlim _fetching = new(1, 1);

    // Imutável e trocado de uma vez: quem lê sem o semáforo nunca vê meia atualização.
    private volatile State _state = State.Empty;

    // Só o estado atual, sem busca: é o que o IssuerSigningKeyResolver, síncrono, lê depois do ResolveAsync.
    public SecurityKey? GetCachedKey(string kid) => _state.Keys.GetValueOrDefault(kid);

    public async Task<SigningKeyStatus> ResolveAsync(string kid, CancellationToken cancellationToken = default)
    {
        var observed = _state;
        var cached = observed.Keys.ContainsKey(kid);

        if (cached && !IsExpired(observed))
        {
            return observed.Resolve(kid);
        }

        if (cached && !observed.LastAttemptSucceeded)
        {
            // O JWKS está fora do ar: só quem o testa paga a espera, e os outros seguem com o cache.
            if (IntervalElapsed(observed) && _fetching.Wait(0, CancellationToken.None))
            {
                await RefreshAndReleaseAsync();
            }
        }
        else
        {
            // Sem a chave, ou com o cache vencido depois de uma busca boa, ninguém passa sem a resposta:
            // a chave pode ter sido retirada.
            try
            {
                await _fetching.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // Desistir da espera não é erro, e a busca de quem segue esperando não é afetada.
                return SigningKeyStatus.Unavailable;
            }

            await RefreshAndReleaseAsync();
        }

        return _state.Resolve(kid);
    }

    // Chamado com o semáforo tomado. Se uma busca terminou enquanto este pedido esperava, o intervalo
    // recomeçou: o resultado dela vale para ele.
    private async Task RefreshAndReleaseAsync()
    {
        try
        {
            var current = _state;
            if (IntervalElapsed(current))
            {
                await RefreshAsync(current);
            }
        }
        finally
        {
            _fetching.Release();
        }
    }

    private async Task RefreshAsync(State previous)
    {
        IReadOnlyDictionary<string, SecurityKey>? keys = null;
        string? failure = null;
        try
        {
            (keys, failure) = await DownloadAsync();
        }
        catch (HttpRequestException exception)
        {
            failure = exception.Message;
        }
        catch (OperationCanceledException)
        {
            // Só o prazo do HttpClient cancela: a busca não usa o cancelamento de quem a começou.
            failure = $"sem resposta completa em {FetchTimeout.TotalSeconds} segundos";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Erro não previsto na busca das chaves públicas.");
        }
        finally
        {
            // A tentativa é registrada em qualquer saída, para o intervalo valer também depois de um defeito.
            var finishedAt = timeProvider.GetTimestamp();
            _state = keys is null
                ? previous with { LastAttemptEnd = finishedAt, LastAttemptSucceeded = false }
                : new State(keys, finishedAt, finishedAt, LastAttemptSucceeded: true);
        }

        if (keys is not null)
        {
            logger.LogInformation("Chaves públicas atualizadas: {KeyCount}.", keys.Count);
        }
        else if (failure is not null)
        {
            logger.LogWarning("A busca das chaves públicas falhou: {Reason}", failure);
        }
    }

    // Devolve as chaves ou o motivo da falha. O motivo não traz nada do corpo da resposta.
    private async Task<(IReadOnlyDictionary<string, SecurityKey>? Keys, string? Failure)> DownloadAsync()
    {
        using var client = httpClientFactory.CreateClient(nameof(SigningKeyCache));
        using var response = await client.GetAsync(configuration["Auth:JwksUrl"]);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return (null, $"resposta com status {(int)response.StatusCode}");
        }

        // Bytes, e não texto: um charset inválido no Content-Type faria a leitura como texto lançar.
        var body = await response.Content.ReadAsByteArrayAsync();

        JsonWebKeySet keySet;
        try
        {
            keySet = new JsonWebKeySet(Encoding.UTF8.GetString(body));
        }
        catch (Exception)
        {
            // O leitor da biblioteca lança tipos variados, e a mensagem pode repetir o corpo.
            return (null, "a resposta não é um JWKS legível");
        }

        var keys = new Dictionary<string, SecurityKey>(StringComparer.Ordinal);
        foreach (var jwk in keySet.Keys)
        {
            if (ImportSigningKey(jwk) is { } key && !keys.TryAdd(key.KeyId, key))
            {
                return (null, "a resposta repete um kid");
            }
        }

        return keys.Count > 0 ? (keys, null) : (null, "a resposta não tem chave aproveitável");
    }

    // Null quando a chave não serve para conferir um token ES256.
    private static ECDsaSecurityKey? ImportSigningKey(JsonWebKey? jwk)
    {
        if (jwk is not { Kty: "EC", Crv: "P-256", Use: null or "sig", Alg: null or SecurityAlgorithms.EcdsaSha256 }
            || string.IsNullOrEmpty(jwk.Kid) || jwk.X is null || jwk.Y is null)
        {
            return null;
        }

        try
        {
            // Sem Dispose: a biblioteca guarda quem usa a chave, e um token ainda pode estar sendo conferido
            // com ela quando o cache é trocado.
            var ecdsa = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = Base64UrlEncoder.DecodeBytes(jwk.X), Y = Base64UrlEncoder.DecodeBytes(jwk.Y) }
            });

            return new ECDsaSecurityKey(ecdsa) { KeyId = jwk.Kid };
        }
        catch (Exception exception) when (
            exception is CryptographicException or PlatformNotSupportedException or FormatException or ArgumentException)
        {
            // Ponto fora da curva ou coordenada ilegível; o tipo da exceção muda com o sistema.
            return null;
        }
    }

    private bool IsExpired(State state) =>
        state.LastSuccess is not { } lastSuccess || timeProvider.GetElapsedTime(lastSuccess) >= Lifetime;

    private bool IntervalElapsed(State state) =>
        state.LastAttemptEnd is not { } lastAttemptEnd
        || timeProvider.GetElapsedTime(lastAttemptEnd) >= MinimumInterval;

    // As horas são de TimeProvider.GetTimestamp(), que não muda com o relógio da máquina.
    private sealed record State(
        IReadOnlyDictionary<string, SecurityKey> Keys,
        long? LastSuccess,
        long? LastAttemptEnd,
        bool LastAttemptSucceeded)
    {
        public static readonly State Empty = new(new Dictionary<string, SecurityKey>(), null, null, false);

        public SigningKeyStatus Resolve(string kid) =>
            Keys.ContainsKey(kid) ? SigningKeyStatus.Known
            : LastAttemptSucceeded ? SigningKeyStatus.Unknown
            : SigningKeyStatus.Unavailable;
    }
}
