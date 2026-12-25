namespace FixedIncome.Api.Authentication;

public static class SigningKeyCacheRegistration
{
    // Não lê configuração: o bundle de migração monta o host sem as chaves Auth.
    public static IServiceCollection AddSigningKeyCache(this IServiceCollection services)
    {
        services.AddHttpClient(nameof(SigningKeyCache), client =>
            {
                // A resposta é lida inteira, então o prazo cobre o corpo e o limite corta antes de guardar tudo.
                client.Timeout = SigningKeyCache.FetchTimeout;
                client.MaxResponseContentBufferSize = SigningKeyCache.MaxResponseBytes;
            })
            // Um redirecionamento poderia trocar as chaves pelas de outro endereço.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddSingleton<SigningKeyCache>();

        return services;
    }
}
