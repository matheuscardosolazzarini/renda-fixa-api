using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FixedIncome.Api.Tests.AssetAndDepositMessagesTests;

namespace FixedIncome.Api.Tests;

// F16, correções do QA (D-14): caracteres do nome e do emissor, de ponta a ponta.
[Collection("PostgreSQL")]
public class AssetTextCharacterTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string RefusedName = "O nome tem um caractere que não pode ser usado. Digite de novo.";
    private const string RefusedIssuer = "O banco ou emissor tem um caractere que não pode ser usado. Digite de novo.";
    private const string EmptyName = "Informe um nome com até 120 caracteres.";
    private const string EmptyIssuer = "Informe um banco ou emissor com até 120 caracteres.";

    [Theory]
    [InlineData("CDB\u0000X", "Banco", RefusedName, "name")]
    [InlineData("CDB\nX", "Banco", RefusedName, "name")]
    [InlineData("CDB\u202EX", "Banco", RefusedName, "name")]
    [InlineData("CDB", "Banco\u0000", RefusedIssuer, "issuer")]
    [InlineData("CDB", "Ban\r\nco", RefusedIssuer, "issuer")]
    [InlineData("CDB", "\u2066Banco", RefusedIssuer, "issuer")]
    [InlineData("\u200B\u2800", "Banco", EmptyName, "name")]
    [InlineData("CDB", "\u3164", EmptyIssuer, "issuer")]
    public async Task Texto_recusado_da_400_no_cadastro_e_na_alteracao_sem_gravar(
        string name, string issuer, string message, string field)
    {
        // Arrange
        var id = await CreateAssetAsync("CDB Banco X", "Banco X");
        var before = (await ReadDataAsync("/api/assets")).GetRawText();

        // Act
        var created = await Client.PostAsJsonAsync("/api/assets", Asset(name, issuer));
        var updated = await Client.PutAsJsonAsync($"/api/assets/{id}", Change(name, issuer));

        // Assert
        await AssertErrorAsync(created, HttpStatusCode.BadRequest, message, field);
        await AssertErrorAsync(updated, HttpStatusCode.BadRequest, message, field);
        Assert.Equal(before, (await ReadDataAsync("/api/assets")).GetRawText());
    }

    [Theory]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467 \U0001F1E7\U0001F1F7")]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F \U0001F44D\U0001F3FD \u2764\uFE0F")]
    [InlineData("Cre\u0301dito \u0628\u0646\u0643 \u05D1\u05E0\u05E7")]
    public async Task Texto_aceito_volta_igual_na_leitura(string text)
    {
        // Arrange
        var id = await CreateAssetAsync(text, text);
        var created = await ReadDataAsync($"/api/assets/{id}");

        // Act
        var updated = await Client.PutAsJsonAsync($"/api/assets/{id}", Change(text + " 2", text + " 2"));
        var read = await ReadDataAsync($"/api/assets/{id}");

        // Assert
        Assert.Equal(text, created.GetProperty("name").GetString());
        Assert.Equal(text, created.GetProperty("issuer").GetString());
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(text + " 2", read.GetProperty("name").GetString());
        Assert.Equal(text + " 2", read.GetProperty("issuer").GetString());
    }

    [Fact]
    public async Task Investimento_gravado_com_caractere_recusado_continua_legivel_e_recebe_deposito()
    {
        // Arrange: a regra só vale na entrada, então o legado entra por SQL.
        const string legacyName = "CDB\n\u202Elegado";
        var assetId = Guid.NewGuid();

        using (var scope = Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FixedIncomeDbContext>();
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO fixed_income_asset (id, owner_id, name, issuer, asset_type, index_type, rate, issue_date, maturity_date)
                VALUES ({assetId}, {TestIdentityProvider.AccountId}, {legacyName}, 'Banco X', 'Cdb', 'PreFixed', 10, {new DateOnly(2025, 1, 2)}, {new DateOnly(2027, 1, 4)});
                """);
        }

        // Act
        var deposit = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId, investedAmount = 100, applicationDate = "2025-06-02" });
        var list = await ReadDataAsync("/api/assets");
        var asset = await ReadDataAsync($"/api/assets/{assetId}");
        var projection = await Client.GetAsync($"/api/assets/{assetId}/projection?referenceDate=2025-12-01");
        var summary = await Client.GetAsync("/api/portfolio/summary?referenceDate=2025-12-01");
        var change = await Client.PutAsJsonAsync($"/api/assets/{assetId}", Change(legacyName, "Banco X"));

        // Assert
        Assert.Equal(HttpStatusCode.Created, deposit.StatusCode);
        Assert.Equal(legacyName, Assert.Single(list.EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(legacyName, asset.GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.OK, projection.StatusCode);
        Assert.Equal(HttpStatusCode.OK, summary.StatusCode);
        await AssertErrorAsync(change, HttpStatusCode.BadRequest, RefusedName, "name");
    }

    private static object Asset(string name, string issuer) => new
    {
        name,
        issuer,
        assetType = "Cdb",
        indexType = "PreFixed",
        rate = 10,
        issueDate = "2025-01-02",
        maturityDate = "2027-01-04"
    };

    private static object Change(string name, string issuer) =>
        new { name, issuer, rate = 10, issueDate = "2025-01-02", maturityDate = "2027-01-04" };

    private async Task<Guid> CreateAssetAsync(string name, string issuer)
    {
        var response = await Client.PostAsJsonAsync("/api/assets", Asset(name, issuer));
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> ReadDataAsync(string url)
    {
        using var json = await ReadJsonAsync(await Client.GetAsync(url));
        return json.RootElement.GetProperty("data").Clone();
    }
}
