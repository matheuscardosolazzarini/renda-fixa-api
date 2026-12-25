using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FixedIncome.Api.Authentication;

// RN-23 a RN-25. Precisa ser chamado depois de AddApplication(): o AddAuthentication registra o relógio
// do sistema se não houver outro, e a API perderia o de Brasília em silêncio.
public static class TokenAuthenticationRegistration
{
    private const int RetryAfterSeconds = 5;

    public static IServiceCollection AddTokenAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // A configuração é lida quando o primeiro pedido chega: o bundle de migração monta o host sem
        // as chaves Auth. Vem depois do AddJwtBearer para valer sobre o que ele lê do ambiente.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IConfiguration, SigningKeyCache, ILoggerFactory>(Configure);

        services.AddAuthorization(options => options.FallbackPolicy =
            new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }

    private static void Configure(
        JwtBearerOptions options, IConfiguration configuration, SigningKeyCache cache, ILoggerFactory loggerFactory)
    {
        var logger = loggerFactory.CreateLogger(typeof(TokenAuthenticationRegistration));

        // Um endereço de metadados no ambiente faria a biblioteca buscar chaves e emissores por conta própria.
        options.Authority = null;
        options.MetadataAddress = null!;
        options.MapInboundClaims = false;
        options.SaveToken = false;
        // Sem isso o WWW-Authenticate diz por que o token foi recusado.
        options.IncludeErrorDetails = false;

        // Objeto novo: o que já vem nas opções pode ter sido alterado pela configuração do ambiente.
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            TryAllIssuerSigningKeys = false,
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidTypes = ["at+jwt"],
            ValidIssuer = configuration["Auth:Issuer"],
            ValidAudience = configuration["Auth:Audience"],
            ClockSkew = TimeSpan.Zero,
            // Lança em vez de devolver lista vazia: sem chave, a biblioteca conferiria o emissor e a audiência
            // de um token sem assinatura conferida, e um forjado geraria o aviso do WarnAboutConfiguration.
            IssuerSigningKeyResolver = (_, _, kid, _) =>
                kid is not null && cache.GetCachedKey(kid) is { } key
                    ? [key]
                    : throw new SecurityTokenSignatureKeyNotFoundException()
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context => ReadTokenAsync(context, cache),
            OnAuthenticationFailed = context => WarnAboutConfiguration(context, logger),
            OnTokenValidated = RequireAccount,
            OnChallenge = Challenge
        };
    }

    // A chave é procurada aqui porque o IssuerSigningKeyResolver é síncrono.
    private static async Task ReadTokenAsync(MessageReceivedContext context, SigningKeyCache cache)
    {
        if (context.HttpContext.GetEndpoint().IsPublic())
        {
            context.NoResult();
            return;
        }

        // A mesma extração da biblioteca, para o kid lido ser o do token que ela vai conferir.
        const string scheme = "Bearer ";
        var authorization = context.Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        context.Token = authorization[scheme.Length..].Trim();
        if (ReadKid(context.Token) is not { } kid)
        {
            return;
        }

        var status = await cache.ResolveAsync(kid, context.HttpContext.RequestAborted);
        if (status == SigningKeyStatus.Unknown)
        {
            // Sem o kid: o motivo vai para o log.
            context.Fail("A chave do token não é publicada.");
        }
        else if (status == SigningKeyStatus.Unavailable)
        {
            context.Fail(new SigningKeyUnavailableException());
        }
    }

    // Null quando o texto não é um JWT ou não tem kid: a biblioteca o recusa, sem busca de chave.
    private static string? ReadKid(string token)
    {
        try
        {
            var kid = new JsonWebToken(token).Kid;

            return string.IsNullOrEmpty(kid) ? null : kid;
        }
        catch (Exception)
        {
            // O leitor lança tipos variados, e uma exceção aqui viraria 500 com o erro no log.
            return null;
        }
    }

    // Só um token assinado pelo renda-fixa-auth e dentro do prazo chega à conferência do emissor e da
    // audiência: um forjado não enche o log. A exceção não é registrada porque a mensagem dela repete o
    // emissor e a audiência do token.
    private static Task WarnAboutConfiguration(AuthenticationFailedContext context, ILogger logger)
    {
        if (context.Exception is SecurityTokenInvalidIssuerException)
        {
            logger.LogWarning(
                "Token recusado pelo emissor. Confira se Auth:Issuer é igual ao Jwt:Issuer do renda-fixa-auth.");
        }
        else if (context.Exception is SecurityTokenInvalidAudienceException)
        {
            logger.LogWarning(
                "Token recusado pela audiência. Confira se Auth:Audience é igual ao Jwt:Audience do renda-fixa-auth.");
        }

        return Task.CompletedTask;
    }

    private static Task RequireAccount(TokenValidatedContext context)
    {
        if (context.SecurityToken is not JsonWebToken token || !HasOneSubject(token)
            || context.Principal?.TryGetAccountId(out _) != true)
        {
            context.Fail("O token não identifica uma conta.");
        }

        return Task.CompletedTask;
    }

    // De dois "sub" no mesmo corpo a biblioteca fica com o último, o que a RFC 7519 permite e a RN-23
    // não: ele aparece uma vez só.
    private static bool HasOneSubject(JsonWebToken token)
    {
        using var payload = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(token.EncodedPayload));

        return payload.RootElement.EnumerateObject()
            .Count(member => member.NameEquals(ClaimsPrincipalExtensions.SubjectClaim)) == 1;
    }

    private static Task Challenge(JwtBearerChallengeContext context)
    {
        if (context.AuthenticateFailure is not SigningKeyUnavailableException)
        {
            return Task.CompletedTask;
        }

        context.HandleResponse();
        // Quem desistiu enquanto esperava a chave é um pedido abandonado, e não um login fora do ar.
        if (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
        }
        else
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        }

        return Task.CompletedTask;
    }
}
