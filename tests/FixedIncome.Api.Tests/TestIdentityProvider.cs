using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace FixedIncome.Api.Tests;

// Um par de chaves ES256 gerado no teste: nenhuma chave fica no repositório.
internal sealed class TestSigningKey(string kid)
{
    private readonly ECDsa _ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string Kid { get; } = kid;

    // Dicionário para o teste poder estragar um campo por vez.
    public Dictionary<string, object?> Jwk()
    {
        var point = _ecdsa.ExportParameters(includePrivateParameters: false).Q;

        return new Dictionary<string, object?>
        {
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["kid"] = Kid,
            ["use"] = "sig",
            ["alg"] = "ES256",
            ["x"] = Base64UrlEncoder.Encode(point.X),
            ["y"] = Base64UrlEncoder.Encode(point.Y)
        };
    }

    public byte[] Sign(byte[] data) => Sign(data, HashAlgorithmName.SHA256);

    public byte[] Sign(byte[] data, HashAlgorithmName hash) => _ecdsa.SignData(data, hash);
}

// Token no formato do renda-fixa-auth, montado à mão para o teste estragar um campo por vez.
internal sealed class TestToken
{
    private readonly TestSigningKey _key;

    public TestToken(TestSigningKey key, Guid accountId)
    {
        _key = key;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Header = new() { ["alg"] = "ES256", ["kid"] = key.Kid, ["typ"] = "at+jwt" };
        Payload = new()
        {
            ["aud"] = TestIdentityProvider.Audience,
            ["iss"] = TestIdentityProvider.Issuer,
            ["exp"] = now + 900,
            ["iat"] = now,
            ["sub"] = accountId.ToString(),
            ["jti"] = Guid.NewGuid().ToString("N")
        };
    }

    public Dictionary<string, object?> Header { get; }

    public Dictionary<string, object?> Payload { get; }

    public string Encode() => Encode(JsonSerializer.Serialize(Payload));

    // Com o corpo em texto, para o que um dicionário não representa (claim repetida).
    public string Encode(string payloadJson)
    {
        var input = $"{Segment(JsonSerializer.Serialize(Header))}.{Segment(payloadJson)}";

        return $"{input}.{Base64UrlEncoder.Encode(_key.Sign(Encoding.ASCII.GetBytes(input)))}";
    }

    public static string Segment(string json) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));
}

// O renda-fixa-auth dos testes da API: um servidor de JWKS por assembly, que vive até o processo sair.
internal static class TestIdentityProvider
{
    public const string Issuer = "rende-auth";
    public const string Audience = "rende-api";

    // A conta do Client dos testes.
    public static readonly Guid AccountId = new("7c1f0e52-3a4b-4e0d-9b8a-2d5c6f1a9e01");

    public static TestSigningKey Key { get; } = new("chave-de-teste");

    // Task.Run: quem chama espera de forma síncrona (construtor do ApiTestBase), e a continuação não
    // pode depender do contexto de sincronização do xUnit.
    private static readonly Lazy<Task<JwksServerStub>> Server = new(() => Task.Run(async () =>
    {
        var server = await JwksServerStub.StartAsync();
        server.Publish(Key);
        return server;
    }));

    public static string JwksUrl => Server.Value.GetAwaiter().GetResult().Url;

    public static string CreateToken(Guid accountId) => new TestToken(Key, accountId).Encode();
}
