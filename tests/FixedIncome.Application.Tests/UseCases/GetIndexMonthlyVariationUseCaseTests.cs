using FixedIncome.Application.Repositories;
using FixedIncome.Application.Services;
using FixedIncome.Application.Tests.TestData;
using FixedIncome.Application.UseCases;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;

namespace FixedIncome.Application.Tests.UseCases;

// RN-20. Valores esperados do caso 13b do IPCA de docs/SPEC-F15-EXECUCAO.md e do caso 15 da
// F12 (docs/SPEC-F12-EXECUCAO.md) para o CDI até 19/11 (0,203307).
public class GetIndexMonthlyVariationUseCaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    // Última cotação em 19/11/2026; o dia útil seguinte é 23/11 (20/11 feriado).
    private static IndexRate[] CdiAte19DeNovembro() =>
    [
        new(IndexType.Cdi, new DateOnly(2026, 11, 16), 0.050788m),
        new(IndexType.Cdi, new DateOnly(2026, 11, 17), 0.050788m),
        new(IndexType.Cdi, new DateOnly(2026, 11, 18), 0.050788m),
        new(IndexType.Cdi, new DateOnly(2026, 11, 19), 0.050788m)
    ];

    // Série 433 de 01/2026 a 09/2026, com deflação em agosto.
    private static IndexRate[] IpcaAteSetembro() =>
    [
        new(IndexType.Ipca, new DateOnly(2026, 1, 1), 0.33m),
        new(IndexType.Ipca, new DateOnly(2026, 2, 1), 0.70m),
        new(IndexType.Ipca, new DateOnly(2026, 3, 1), 0.88m),
        new(IndexType.Ipca, new DateOnly(2026, 4, 1), 0.67m),
        new(IndexType.Ipca, new DateOnly(2026, 5, 1), 0.58m),
        new(IndexType.Ipca, new DateOnly(2026, 6, 1), 0.16m),
        new(IndexType.Ipca, new DateOnly(2026, 7, 1), 0.07m),
        new(IndexType.Ipca, new DateOnly(2026, 8, 1), -0.32m),
        new(IndexType.Ipca, new DateOnly(2026, 9, 1), 0.82m)
    ];

    [Fact]
    public async Task Indexador_pre_fixado_retorna_400_sem_consultar_os_repositorios()
    {
        // Arrange
        var harness = new Harness(CdiAte19DeNovembro());

        // Act
        var response = await harness.UseCase.ExecuteAsync(
            IndexType.PreFixed, new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 19));

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal("Só temos cotações do CDI e da inflação (IPCA).", response.Message);
        Assert.Equal(0, harness.RepositoryCalls);
    }

    [Fact]
    public async Task Data_inicial_posterior_a_data_final_retorna_400_sem_consultar_os_repositorios()
    {
        // Arrange
        var harness = new Harness(CdiAte19DeNovembro());

        // Act
        var response = await harness.UseCase.ExecuteAsync(
            IndexType.Cdi, new DateOnly(2026, 11, 18), new DateOnly(2026, 11, 17));

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal("A data inicial não pode ser depois da data final.", response.Message);
        Assert.Equal(0, harness.RepositoryCalls);
    }

    [Fact]
    public async Task Cdi_com_from_igual_a_to_retorna_400_de_periodo_vazio_sem_consultar_os_repositorios()
    {
        // Arrange
        var harness = new Harness(CdiAte19DeNovembro());

        // Act
        var response = await harness.UseCase.ExecuteAsync(
            IndexType.Cdi, new DateOnly(2026, 11, 17), new DateOnly(2026, 11, 17));

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal(
            "No CDI, a data final precisa ser depois da data inicial.",
            response.Message);
        Assert.Equal(0, harness.RepositoryCalls);
    }

    [Theory]
    [InlineData(IndexType.Cdi)]
    [InlineData(IndexType.Ipca)]
    public async Task Periodo_acima_de_120_meses_retorna_400_sem_consultar_os_repositorios(IndexType indexType)
    {
        // Arrange
        var harness = new Harness(CdiAte19DeNovembro());

        // Act
        var response = await harness.UseCase.ExecuteAsync(
            indexType, new DateOnly(2016, 12, 15), new DateOnly(2026, 12, 16));

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal(
            "O período pode ter no máximo 10 anos. Começando em 15/12/2016, a data final vai até 15/12/2026.",
            response.Message);
        Assert.Equal(0, harness.RepositoryCalls);
    }

    [Fact]
    public async Task Cdi_com_to_depois_da_ultima_cotacao_retorna_200_com_os_campos_do_dominio_no_dto()
    {
        // Arrange: de 16/11 a 19/11 são 4 dias úteis; a variação é a do caso 15 da F12.
        var harness = new Harness(CdiAte19DeNovembro());

        // Act
        var response = await harness.UseCase.ExecuteAsync(
            IndexType.Cdi, new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 26));

        // Assert
        Assert.Equal(200, response.StatusCode);
        var data = response.Data!;
        Assert.Equal(IndexType.Cdi, data.IndexType);
        Assert.Equal(new DateOnly(2026, 11, 16), data.From);
        Assert.Equal(new DateOnly(2026, 11, 26), data.To);
        Assert.Equal(new DateOnly(2026, 11, 23), data.EffectiveTo);
        var item = Assert.Single(data.Months);
        Assert.Equal(new DateOnly(2026, 11, 1), item.Month);
        Assert.Equal(new DateOnly(2026, 11, 16), item.From);
        Assert.Equal(new DateOnly(2026, 11, 23), item.EffectiveTo);
        Assert.Equal(0.203307m, item.VariationPercentage);
        Assert.True(item.IsPartial);
    }

    [Fact]
    public async Task Ipca_com_to_depois_do_ultimo_mes_publicado_retorna_um_item_por_mes_e_effective_to_no_ultimo_dia_dele()
    {
        // Arrange: caso 13b.
        var harness = new Harness(IpcaAteSetembro());

        // Act
        var response = await harness.UseCase.ExecuteAsync(
            IndexType.Ipca, new DateOnly(2026, 8, 20), new DateOnly(2026, 11, 26));

        // Assert
        Assert.Equal(200, response.StatusCode);
        var data = response.Data!;
        Assert.Equal(IndexType.Ipca, data.IndexType);
        Assert.Equal(new DateOnly(2026, 8, 20), data.From);
        Assert.Equal(new DateOnly(2026, 11, 26), data.To);
        Assert.Equal(new DateOnly(2026, 9, 30), data.EffectiveTo);
        Assert.Equal(2, data.Months.Count);
        Assert.Equal(new DateOnly(2026, 8, 1), data.Months[0].Month);
        Assert.Equal(new DateOnly(2026, 8, 20), data.Months[0].From);
        Assert.Equal(new DateOnly(2026, 8, 31), data.Months[0].EffectiveTo);
        Assert.Equal(-0.32m, data.Months[0].VariationPercentage);
        Assert.False(data.Months[0].IsPartial);
        Assert.Equal(new DateOnly(2026, 9, 1), data.Months[1].Month);
        Assert.Equal(new DateOnly(2026, 9, 1), data.Months[1].From);
        Assert.Equal(new DateOnly(2026, 9, 30), data.Months[1].EffectiveTo);
        Assert.Equal(0.82m, data.Months[1].VariationPercentage);
        Assert.False(data.Months[1].IsPartial);
    }

    [Theory]
    [InlineData(IndexType.Cdi)]
    [InlineData(IndexType.Ipca)]
    public async Task Periodo_sem_cotacao_retorna_200_com_lista_vazia_e_effective_to_nulo(IndexType indexType)
    {
        // Arrange: sem nenhuma cotação do indexador pedido.
        var harness = new Harness([]);

        // Act
        var response = await harness.UseCase.ExecuteAsync(
            indexType, new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 26));

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Empty(response.Data!.Months);
        Assert.Null(response.Data.EffectiveTo);
        Assert.Equal(indexType, response.Data.IndexType);
    }

    [Fact]
    public async Task Cdi_com_lacuna_antes_da_ultima_cotacao_retorna_400_com_a_data_ausente()
    {
        // Arrange: falta 17/11, anterior à última cotação.
        var rates = CdiAte19DeNovembro().Where(rate => rate.ReferenceDate != new DateOnly(2026, 11, 17)).ToArray();
        var harness = new Harness(rates);

        // Act
        var response = await harness.UseCase.ExecuteAsync(
            IndexType.Cdi, new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 26));

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal("Não temos a cotação do CDI de 17/11/2026. Escolha outro período.", response.Message);
    }

    // Reúne o caso de uso e os stubs, para o teste contar as consultas feitas aos repositórios.
    private sealed class Harness
    {
        private readonly HolidayRepositoryStub _holidays = new(TestMarket.HolidaysWith2026());
        private readonly IndexRateRepositoryStub _rates;

        public Harness(IReadOnlyList<IndexRate> rates)
        {
            _rates = new IndexRateRepositoryStub(rates);
            UseCase = new GetIndexMonthlyVariationUseCase(
                new MarketDataLoader(_holidays, _rates, new TimeProviderStub(Now)));
        }

        public GetIndexMonthlyVariationUseCase UseCase { get; }

        public int RepositoryCalls => _holidays.Calls + _rates.Calls;
    }

    private sealed class TimeProviderStub : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public TimeProviderStub(DateTimeOffset now)
        {
            _now = now;
        }

        public override DateTimeOffset GetUtcNow() => _now;

        // Brasília fixo em UTC-3 (sem horário de verão desde 2019), para os testes não
        // dependerem do fuso nem do tzdata da máquina.
        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone(
            "America/Sao_Paulo", TimeSpan.FromHours(-3), "Brasília", "Brasília");
    }

    private sealed class HolidayRepositoryStub : IHolidayRepository
    {
        private readonly IEnumerable<Holiday> _holidays;

        public HolidayRepositoryStub(IEnumerable<Holiday> holidays)
        {
            _holidays = holidays;
        }

        public int Calls { get; private set; }

        public Task<IEnumerable<Holiday>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(_holidays);
        }
    }

    private sealed class IndexRateRepositoryStub : IIndexRateRepository
    {
        private readonly IReadOnlyList<IndexRate> _rates;

        public IndexRateRepositoryStub(IReadOnlyList<IndexRate> rates)
        {
            _rates = rates;
        }

        public int Calls { get; private set; }

        public Task<IEnumerable<IndexRate>> GetByIndexTypeAndPeriodAsync(IndexType indexType, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(_rates
                .Where(r => r.IndexType == indexType && r.ReferenceDate >= from && r.ReferenceDate <= to)
                .AsEnumerable());
        }

        public Task<IndexRate?> GetLastBeforeAsync(IndexType indexType, DateOnly date)
        {
            Calls++;
            return Task.FromResult(_rates
                .Where(r => r.IndexType == indexType && r.ReferenceDate < date)
                .OrderByDescending(r => r.ReferenceDate)
                .FirstOrDefault());
        }

        public Task<DateOnly?> GetLastReferenceDateAsync(IndexType indexType, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(_rates.Where(r => r.IndexType == indexType).Select(r => (DateOnly?)r.ReferenceDate).Max());
        }

        public Task UpsertAsync(IEnumerable<IndexRate> rates) => Task.CompletedTask;
    }
}
