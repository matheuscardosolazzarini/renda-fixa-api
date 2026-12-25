using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FixedIncome.Api.Tests;

// RN-26: o dono vem sempre do token, nunca do corpo ou da URL, não muda e não aparece nas respostas.
[Collection("PostgreSQL")]
public class AssetOwnerTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private static readonly Guid OtherAccount = Guid.Parse("7d0c3b52-2f4e-4a57-9a43-6c1f0f7d9b21");
    private static readonly Guid ForgedOwner = Guid.Parse("c5a1f2e8-90b4-4d17-8f02-3b6e1a2d4c55");

    [Fact]
    public async Task Cadastro_grava_como_dona_a_conta_do_token()
    {
        // Arrange
        using var otherClient = CreateClient(OtherAccount);

        // Act
        var first = await CreateAssetAsync(Client, "/api/assets", Asset());
        var second = await CreateAssetAsync(otherClient, "/api/assets", Asset());

        // Assert
        Assert.Equal(TestIdentityProvider.AccountId, await ReadOwnerAsync(first));
        Assert.Equal(OtherAccount, await ReadOwnerAsync(second));
    }

    [Fact]
    public async Task Dono_enviado_no_corpo_ou_na_url_do_cadastro_e_ignorado()
    {
        // Arrange
        var body = new
        {
            name = "CDB Banco X",
            issuer = "Banco X",
            assetType = "Cdb",
            indexType = "PreFixed",
            rate = 12,
            issueDate = "2025-01-01",
            maturityDate = "2027-01-01",
            ownerId = ForgedOwner,
            owner_id = ForgedOwner
        };

        // Act
        var id = await CreateAssetAsync(Client, $"/api/assets?ownerId={ForgedOwner}", body);

        // Assert
        Assert.Equal(TestIdentityProvider.AccountId, await ReadOwnerAsync(id));
    }

    [Fact]
    public async Task Alteracao_nao_muda_a_dona_do_investimento()
    {
        // Arrange
        var id = await CreateAssetAsync(Client, "/api/assets", Asset());

        // Act
        var response = await Client.PutAsJsonAsync($"/api/assets/{id}?ownerId={ForgedOwner}", new
        {
            name = "CDB novo nome",
            issuer = "Banco X",
            rate = 13,
            issueDate = "2025-01-01",
            maturityDate = "2027-01-01",
            ownerId = ForgedOwner
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TestIdentityProvider.AccountId, await ReadOwnerAsync(id));
    }

    [Fact]
    public async Task Nenhuma_resposta_tem_o_dono()
    {
        // Arrange
        var created = await Client.PostAsJsonAsync("/api/assets", Asset());
        using var json = await ReadJsonAsync(created);
        var id = json.RootElement.GetProperty("data").GetProperty("id").GetGuid();
        var deposit = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId = id, investedAmount = 100, applicationDate = "2025-06-02" });
        using var depositJson = await ReadJsonAsync(deposit);
        var positionId = depositJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        // Act
        var responses = new[]
        {
            created,
            deposit,
            await Client.GetAsync("/api/assets"),
            await Client.GetAsync($"/api/assets/{id}"),
            await Client.GetAsync($"/api/assets/{id}/projection?referenceDate=2025-12-01"),
            await Client.GetAsync("/api/positions"),
            await Client.GetAsync($"/api/positions/{positionId}/projection?referenceDate=2025-12-01"),
            await Client.GetAsync("/api/portfolio/summary?referenceDate=2025-12-01"),
            await Client.PutAsJsonAsync($"/api/assets/{id}", new
            {
                name = "CDB novo nome",
                issuer = "Banco X",
                rate = 12,
                issueDate = "2025-01-01",
                maturityDate = "2027-01-01"
            })
        };

        // Assert
        foreach (var response in responses)
        {
            Assert.True(response.IsSuccessStatusCode, response.RequestMessage!.RequestUri!.ToString());
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("owner", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(TestIdentityProvider.AccountId.ToString(), body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Contrato_publicado_nao_tem_o_dono()
    {
        // Arrange: a API de teste no ar; o contrato independe de dados.
        // Act
        var swagger = await Client.GetStringAsync("/swagger/v1/swagger.json");

        // Assert
        Assert.Contains("CreateAssetRequest", swagger);
        Assert.DoesNotContain("owner", swagger, StringComparison.OrdinalIgnoreCase);
    }

    private static object Asset() => new
    {
        name = "CDB Banco X",
        issuer = "Banco X",
        assetType = "Cdb",
        indexType = "PreFixed",
        rate = 12,
        issueDate = "2025-01-01",
        maturityDate = "2027-01-01"
    };

    private static async Task<Guid> CreateAssetAsync(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private async Task<Guid> ReadOwnerAsync(Guid assetId)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FixedIncomeDbContext>();
        return await context.Database
            .SqlQuery<Guid>($"SELECT owner_id AS \"Value\" FROM fixed_income_asset WHERE id = {assetId}")
            .SingleAsync();
    }
}
