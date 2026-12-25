using System.Net;
using System.Net.Http.Json;
using FixedIncome.Application.Common;
using FixedIncome.Application.Repositories;
using FixedIncome.Domain.Entities;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace FixedIncome.Api.Tests;

// RN-22, com um teto pequeno por configuração no lugar de mil depósitos.
[Collection("PostgreSQL")]
public class DepositCapTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string CapMessage = "Sua carteira chegou ao limite de 2 depósitos e não aceita novos.";

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.UseSetting("Portfolio:MaxPositions", "2");

    [Fact]
    public async Task Deposito_alem_do_teto_configurado_e_recusado_e_nao_e_gravado()
    {
        // Arrange
        var assetId = await CreateAssetAsync();
        var first = await DepositAsync(assetId);
        var second = await DepositAsync(assetId);

        // Act
        var third = await DepositAsync(assetId);

        // Assert
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        await AssetAndDepositMessagesTests.AssertErrorAsync(third, HttpStatusCode.BadRequest, CapMessage);
        Assert.Equal(2, await CountPositionsAsync());
    }

    [Fact]
    public async Task Erro_de_validacao_e_404_saem_antes_da_recusa_pelo_teto()
    {
        // Arrange
        var assetId = await CreateAssetAsync();
        await DepositAsync(assetId);
        await DepositAsync(assetId);

        // Act
        var invalid = await DepositAsync(assetId, amount: 0);
        var unknown = await DepositAsync(Guid.NewGuid());

        // Assert
        await AssetAndDepositMessagesTests.AssertErrorAsync(
            invalid, HttpStatusCode.BadRequest, "O valor do depósito precisa ser maior que zero.", "investedAmount");
        await AssetAndDepositMessagesTests.AssertErrorAsync(
            unknown, HttpStatusCode.NotFound, "Não encontramos este investimento.", "assetId");
    }

    [Fact]
    public async Task Carteira_acima_do_teto_continua_com_resumo_e_projecoes()
    {
        // Arrange
        var assetId = await CreateAssetAsync();
        await DepositAsync(assetId);
        await DepositAsync(assetId);
        var positionId = await AddPositionBypassingCapAsync(assetId);

        // Act
        var summary = await Client.GetAsync("/api/portfolio/summary?referenceDate=2026-01-05");
        var assetProjection = await Client.GetAsync($"/api/assets/{assetId}/projection?referenceDate=2026-01-05");
        var positionProjection = await Client.GetAsync(
            $"/api/positions/{positionId}/projection?referenceDate=2026-01-05");

        // Assert
        Assert.Equal(3, await CountPositionsAsync());
        Assert.Equal(HttpStatusCode.OK, summary.StatusCode);
        Assert.Equal(HttpStatusCode.OK, assetProjection.StatusCode);
        Assert.Equal(HttpStatusCode.OK, positionProjection.StatusCode);
        using var json = await ReadJsonAsync(summary);
        Assert.Equal(300m, json.RootElement.GetProperty("data").GetProperty("totalInvestedAmount").GetDecimal());
    }

    [Fact]
    public async Task Conta_no_teto_nao_impede_a_outra_de_depositar()
    {
        // Arrange
        using var otherClient = CreateClient(Guid.NewGuid());
        var otherAssetId = await CreateAssetAsync(otherClient);
        await DepositAsync(otherAssetId, client: otherClient);
        await DepositAsync(otherAssetId, client: otherClient);
        var assetId = await CreateAssetAsync();

        // Act
        var first = await DepositAsync(assetId);
        var second = await DepositAsync(assetId);
        var third = await DepositAsync(assetId);
        var otherThird = await DepositAsync(otherAssetId, client: otherClient);

        // Assert: a contagem de cada conta ignora os depósitos da outra.
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        await AssetAndDepositMessagesTests.AssertErrorAsync(third, HttpStatusCode.BadRequest, CapMessage);
        await AssetAndDepositMessagesTests.AssertErrorAsync(otherThird, HttpStatusCode.BadRequest, CapMessage);
    }

    private async Task<Guid> CreateAssetAsync(HttpClient? client = null)
    {
        var response = await (client ?? Client).PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest());
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> DepositAsync(Guid assetId, int amount = 100, HttpClient? client = null) =>
        (client ?? Client).PostAsJsonAsync(
            "/api/positions", new { assetId, investedAmount = amount, applicationDate = "2025-06-02" });

    private async Task<int> CountPositionsAsync()
    {
        using var json = await ReadJsonAsync(await Client.GetAsync("/api/positions"));
        return json.RootElement.GetProperty("data").GetArrayLength();
    }

    // Uma carteira que já passa do teto, como a de quem baixou o valor depois de registrar.
    private async Task<Guid> AddPositionBypassingCapAsync(Guid assetId)
    {
        using var scope = Services.CreateScope();
        var asset = await scope.ServiceProvider.GetRequiredService<IFixedIncomeAssetRepository>()
            .GetByIdAsync(TestIdentityProvider.AccountId, assetId);
        var position = new Position(asset!, 100m, new DateOnly(2025, 6, 2));
        await scope.ServiceProvider.GetRequiredService<IPositionRepository>().AddAsync(position, asset!);
        return position.Id;
    }
}

[Collection("PostgreSQL")]
public class DefaultDepositCapTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public void Sem_a_chave_o_teto_de_depositos_e_1000()
    {
        // Act
        var limits = Services.GetRequiredService<PortfolioLimits>();

        // Assert
        Assert.Equal(1_000, limits.MaxPositions);
    }
}
