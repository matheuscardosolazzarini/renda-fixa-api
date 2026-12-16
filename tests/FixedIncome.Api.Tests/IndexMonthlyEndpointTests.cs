using System.Net;
using System.Text.Json;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FixedIncome.Api.Tests;

// F15, RN-20: variação mês a mês de um indexador. Valores esperados dos casos 22 e 23 de
// docs/SPEC-F15-EXECUCAO.md. Leitura: não entra no limite de escritas. O "hoje" do MarketData não
// influencia a RN-13 (corte pela última cotação), então o relógio real não afeta estes casos.
[Collection("PostgreSQL")]
public class IndexMonthlyEndpointTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    // Feriados nacionais de 2026 entre 16/09 e 14/12 (07/09 fica fora do período semeado).
    private static readonly DateOnly[] Holidays =
    [
        new(2026, 10, 12), new(2026, 11, 2), new(2026, 11, 15), new(2026, 11, 20)
    ];

    // Caso 22: CDI sintético de 16/09 a 14/12/2026, uma taxa por mês (% ao dia). Última cotação em
    // 14/12, então o corte é 15/12.
    [Fact]
    public async Task Variacao_mensal_do_cdi_retorna_200_com_o_contrato_e_o_percentual_com_6_casas()
    {
        // Arrange
        await SemearCdiSinteticoAsync();

        // Act
        var response = await Client.GetAsync("/api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var data = json.RootElement.GetProperty("data");
        Assert.Equal("Cdi", data.GetProperty("indexType").GetString());
        Assert.Equal("2026-09-16", data.GetProperty("from").GetString());
        Assert.Equal("2027-01-20", data.GetProperty("to").GetString());
        Assert.Equal("2026-12-15", data.GetProperty("effectiveTo").GetString());

        var months = data.GetProperty("months").EnumerateArray().ToList();
        Assert.Equal(4, months.Count);
        AssertItem(months[0], "2026-09-01", "2026-09-16", "2026-10-01", "0.551377", true);
        AssertItem(months[1], "2026-10-01", "2026-10-01", "2026-11-01", "1.267589", false);
        AssertItem(months[2], "2026-11-01", "2026-11-01", "2026-12-01", "0.571542", false);
        AssertItem(months[3], "2026-12-01", "2026-12-01", "2026-12-15", "0.200180", true);
        Assert.All(months, month => Assert.Equal(
            ["month", "from", "effectiveTo", "variationPercentage", "isPartial"],
            month.EnumerateObject().Select(p => p.Name).ToArray()));
    }

    // Caso 23: a escala do mês único sai com 4 casas, por isso a comparação é por valor.
    [Fact]
    public async Task Variacao_mensal_do_ipca_retorna_200_com_um_item_por_mes_e_is_partial_falso()
    {
        // Arrange
        await SemearIpcaAteSetembroAsync();

        // Act
        var response = await Client.GetAsync("/api/indexes/Ipca/monthly?from=2026-06-10&to=2026-09-20");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var data = json.RootElement.GetProperty("data");
        Assert.Equal("Ipca", data.GetProperty("indexType").GetString());
        Assert.Equal("2026-09-20", data.GetProperty("effectiveTo").GetString());

        var months = data.GetProperty("months").EnumerateArray().ToList();
        Assert.Equal(4, months.Count);
        AssertItemByValue(months[0], "2026-06-01", "2026-06-10", "2026-06-30", 0.16m);
        AssertItemByValue(months[1], "2026-07-01", "2026-07-01", "2026-07-31", 0.07m);
        AssertItemByValue(months[2], "2026-08-01", "2026-08-01", "2026-08-31", -0.32m);
        AssertItemByValue(months[3], "2026-09-01", "2026-09-01", "2026-09-20", 0.82m);
    }

    [Fact]
    public async Task Cada_item_mensal_do_cdi_e_igual_ao_acumulado_do_mesmo_periodo()
    {
        // Arrange
        await SemearCdiSinteticoAsync();

        // Act
        var response = await Client.GetAsync("/api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20");

        // Assert: critério 1 da F15 ponta a ponta.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        await AssertCadaItemIgualAoAcumuladoAsync("Cdi", json);
    }

    [Fact]
    public async Task Cada_item_mensal_do_ipca_e_igual_ao_acumulado_do_mesmo_periodo()
    {
        // Arrange
        await SemearIpcaAteSetembroAsync();

        // Act
        var response = await Client.GetAsync("/api/indexes/Ipca/monthly?from=2026-06-10&to=2026-09-20");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        await AssertCadaItemIgualAoAcumuladoAsync("Ipca", json);
    }

    [Theory]
    [InlineData("Cdi")]
    [InlineData("Ipca")]
    public async Task Variacao_mensal_sem_cotacao_retorna_200_com_months_vazio_e_effective_to_nulo(string indexType)
    {
        // Act
        var response = await Client.GetAsync($"/api/indexes/{indexType}/monthly?from=2026-09-16&to=2026-12-20");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var data = json.RootElement.GetProperty("data");
        Assert.Empty(data.GetProperty("months").EnumerateArray());
        Assert.True(data.TryGetProperty("effectiveTo", out var effectiveTo));
        Assert.Equal(JsonValueKind.Null, effectiveTo.ValueKind);
    }

    // Perto de DateOnly.MaxValue o limite de 120 meses não pode estourar (era 500); com séries
    // semeadas, para o caminho passar pelo carregamento do mercado e pelo calendário.
    [Theory]
    [InlineData("Cdi")]
    [InlineData("Ipca")]
    public async Task Variacao_mensal_em_9999_retorna_200_com_months_vazio_e_nunca_500(string indexType)
    {
        // Arrange
        await SemearCdiSinteticoAsync();
        await SemearIpcaAteSetembroAsync();

        // Act
        var response = await Client.GetAsync($"/api/indexes/{indexType}/monthly?from=9999-01-01&to=9999-12-31");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var data = json.RootElement.GetProperty("data");
        Assert.Empty(data.GetProperty("months").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("effectiveTo").ValueKind);
    }

    [Fact]
    public async Task Variacao_mensal_sem_from_retorna_400_informando_o_campo_obrigatorio()
    {
        // Act
        var response = await Client.GetAsync("/api/indexes/Cdi/monthly?to=2026-10-01");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal("O campo 'from' é obrigatório.", json.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Variacao_mensal_sem_to_retorna_400_informando_o_campo_obrigatorio()
    {
        // Act
        var response = await Client.GetAsync("/api/indexes/Cdi/monthly?from=2026-09-01");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal("O campo 'to' é obrigatório.", json.RootElement.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("99")]
    public async Task Variacao_mensal_com_indexador_numerico_na_rota_retorna_400(string numero)
    {
        // Act
        var response = await Client.GetAsync($"/api/indexes/{numero}/monthly?from=2026-09-01&to=2026-10-01");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal("O valor do campo 'indexType' é inválido.", json.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Variacao_mensal_do_indexador_pre_fixado_retorna_400()
    {
        // Act
        var response = await Client.GetAsync("/api/indexes/PreFixed/monthly?from=2026-09-01&to=2026-10-01");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal("Só há cotação para CDI e IPCA.", json.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Variacao_mensal_com_from_depois_de_to_retorna_400()
    {
        // Act
        var response = await Client.GetAsync("/api/indexes/Ipca/monthly?from=2026-10-01&to=2026-09-01");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(
            "A data inicial não pode ser posterior à data final.",
            json.RootElement.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("Cdi")]
    [InlineData("Ipca")]
    public async Task Variacao_mensal_de_periodo_acima_de_120_meses_retorna_400(string indexType)
    {
        // Act: 2016-12-15 a 2026-12-15 passaria; o dia seguinte já não.
        var response = await Client.GetAsync($"/api/indexes/{indexType}/monthly?from=2016-12-15&to=2026-12-16");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(
            "O período não pode passar de 120 meses: com início em 2016-12-15, "
            + "a data final vai até 2026-12-15.",
            json.RootElement.GetProperty("message").GetString());
    }

    private static void AssertItem(
        JsonElement item, string month, string from, string effectiveTo, string percentageLiteral, bool isPartial)
    {
        Assert.Equal(month, item.GetProperty("month").GetString());
        Assert.Equal(from, item.GetProperty("from").GetString());
        Assert.Equal(effectiveTo, item.GetProperty("effectiveTo").GetString());
        Assert.Equal(percentageLiteral, item.GetProperty("variationPercentage").GetRawText());
        Assert.Equal(isPartial, item.GetProperty("isPartial").GetBoolean());
    }

    private static void AssertItemByValue(
        JsonElement item, string month, string from, string effectiveTo, decimal percentage)
    {
        Assert.Equal(month, item.GetProperty("month").GetString());
        Assert.Equal(from, item.GetProperty("from").GetString());
        Assert.Equal(effectiveTo, item.GetProperty("effectiveTo").GetString());
        Assert.Equal(percentage, item.GetProperty("variationPercentage").GetDecimal());
        Assert.False(item.GetProperty("isPartial").GetBoolean());
    }

    private async Task AssertCadaItemIgualAoAcumuladoAsync(string indexType, JsonDocument monthly)
    {
        var months = monthly.RootElement.GetProperty("data").GetProperty("months").EnumerateArray().ToList();
        Assert.NotEmpty(months);

        foreach (var item in months)
        {
            var from = item.GetProperty("from").GetString();
            var effectiveTo = item.GetProperty("effectiveTo").GetString();

            var response = await Client.GetAsync($"/api/indexes/{indexType}/accumulated?from={from}&to={effectiveTo}");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var accumulated = await ReadJsonAsync(response);
            var data = accumulated.RootElement.GetProperty("data");
            Assert.Equal(effectiveTo, data.GetProperty("effectiveTo").GetString());
            Assert.Equal(
                item.GetProperty("variationPercentage").GetDecimal(),
                data.GetProperty("accumulatedPercentage").GetDecimal());
        }
    }

    // Série 12 sintética: 0,05 em setembro, 0,06 em outubro, 0,03 em novembro e 0,02 em dezembro.
    private async Task SemearCdiSinteticoAsync()
    {
        var rates = new List<IndexRate>();
        for (var day = new DateOnly(2026, 9, 16); day <= new DateOnly(2026, 12, 14); day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || Holidays.Contains(day))
            {
                continue;
            }

            var value = day.Month switch { 9 => 0.05m, 10 => 0.06m, 11 => 0.03m, _ => 0.02m };
            rates.Add(new IndexRate(IndexType.Cdi, day, value));
        }

        await SalvarAsync(rates);
    }

    // Série 433 de 01/2026 a 09/2026 (a mesma do caso 17b da F12).
    private async Task SemearIpcaAteSetembroAsync()
    {
        var values = new[] { 0.33m, 0.70m, 0.88m, 0.67m, 0.58m, 0.16m, 0.07m, -0.32m, 0.82m };

        await SalvarAsync(values.Select((value, index) =>
            new IndexRate(IndexType.Ipca, new DateOnly(2026, 1 + index, 1), value)));
    }

    private async Task SalvarAsync(IEnumerable<IndexRate> rates)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FixedIncomeDbContext>();
        context.IndexRates.AddRange(rates);
        await context.SaveChangesAsync();
    }
}
