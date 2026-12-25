using FixedIncome.Api.Authentication;
using FixedIncome.Application.Services;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FixedIncome.Api.Tests;

[Collection("PostgreSQL")]
public class AuthenticationCompositionTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task A_api_montada_busca_as_chaves_no_endereco_configurado()
    {
        // Arrange
        var cache = Services.GetRequiredService<SigningKeyCache>();

        // Act
        var status = await cache.ResolveAsync(TestIdentityProvider.Key.Kid);

        // Assert
        Assert.Equal(SigningKeyStatus.Known, status);
        Assert.Same(cache, Services.GetRequiredService<SigningKeyCache>());
    }

    // O registro do login não pode trocar o relógio de Brasília pelo do sistema (D-4): a data de
    // "hoje" mudaria entre 21h e 24h.
    [Fact]
    public async Task Com_a_autenticacao_registrada_o_relogio_continua_sendo_o_de_brasilia()
    {
        // Arrange
        var schemes = Services.GetRequiredService<IAuthenticationSchemeProvider>();

        // Act
        var scheme = await schemes.GetDefaultAuthenticateSchemeAsync();
        var timeProvider = Services.GetRequiredService<TimeProvider>();

        // Assert
        Assert.Equal("Bearer", scheme?.Name);
        Assert.IsType<BrasiliaTimeProvider>(timeProvider);
    }
}

// D-4: a configuração que o framework lê sozinho do ambiente não pode afrouxar a conferência.
[Collection("PostgreSQL")]
public class EnvironmentBearerOptionsTests(PostgreSqlFixture postgres) : ApiTestBase(postgres), IAsyncLifetime
{
    // Recebe o que a biblioteca buscaria por conta própria. No inicializador porque o construtor da base
    // já usa o endereço.
    private readonly JwksServerStub _authority = Task.Run(JwksServerStub.StartAsync).GetAwaiter().GetResult();

    public Task InitializeAsync() => Task.CompletedTask;

    Task IAsyncLifetime.DisposeAsync() => _authority.DisposeAsync().AsTask();

    protected override void ConfigureTestSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("Authentication:Schemes:Bearer:ValidIssuers:0", "outro-emissor");
        builder.UseSetting("Authentication:Schemes:Bearer:ValidAudiences:0", "outra-api");
        builder.UseSetting("Authentication:Schemes:Bearer:Authority", _authority.Url);
        builder.UseSetting("Authentication:Schemes:Bearer:MetadataAddress", _authority.Url);
        // Sem isso a biblioteca recusaria o endereço http antes de consultá-lo.
        builder.UseSetting("Authentication:Schemes:Bearer:RequireHttpsMetadata", "false");
        builder.UseSetting("Authentication:Schemes:Bearer:SaveToken", "true");
        builder.UseSetting("Authentication:Schemes:Bearer:IncludeErrorDetails", "true");
        builder.UseSetting("Authentication:Schemes:Bearer:MapInboundClaims", "true");
    }

    [Fact]
    public async Task O_endereco_de_metadados_do_ambiente_nao_recebe_nenhum_pedido()
    {
        // Arrange
        using var client = CreateClient();

        // Act
        using var response = await client.GetAsync("/api/assets");

        // Assert
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, _authority.RequestCount);
    }

    [Fact]
    public void As_opcoes_montadas_ignoram_o_ambiente_no_que_afrouxaria_a_conferencia()
    {
        // Arrange
        var monitor = Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>();

        // Act
        var options = monitor.Get(JwtBearerDefaults.AuthenticationScheme);

        // Assert
        Assert.Null(options.Authority);
        Assert.Null(options.MetadataAddress);
        Assert.Null(options.ConfigurationManager);
        Assert.False(options.SaveToken);
        Assert.False(options.IncludeErrorDetails);
        Assert.False(options.MapInboundClaims);
        Assert.False(options.TokenValidationParameters.TryAllIssuerSigningKeys);
    }

    [Theory]
    [InlineData("iss", "outro-emissor")]
    [InlineData("aud", "outra-api")]
    public async Task Emissor_e_audiencia_do_ambiente_nao_passam_a_valer(string claim, string value)
    {
        // Arrange
        var token = new TestToken(TestIdentityProvider.Key, TestIdentityProvider.AccountId);
        token.Payload[claim] = value;
        using var client = CreateAnonymousClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {token.Encode()}");

        // Act
        using var accepted = await Client.GetAsync("/api/assets");
        using var refused = await client.GetAsync("/api/assets");

        // Assert
        Assert.Equal(System.Net.HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, refused.StatusCode);
    }
}
