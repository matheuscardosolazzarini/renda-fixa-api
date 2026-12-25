using System.Globalization;
using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.Repositories;
using FixedIncome.Application.Tests.TestData;
using FixedIncome.Application.UseCases;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;

namespace FixedIncome.Application.Tests.UseCases;

public class CreatePositionUseCaseTests
{
    private const int Cap = 1_000;

    // A carteira do stub começa vazia, longe do teto, nos testes que não são sobre ele.
    private static readonly PortfolioLimits SemAtingirOTeto = new(Cap);

    private static FixedIncomeAsset CriarTitulo()
    {
        return new FixedIncomeAsset(
            TestOwner.Id,
            "CDB Banco X", "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m,
            new DateOnly(2025, 1, 1), new DateOnly(2027, 1, 1));
    }

    [Fact]
    public async Task Aporte_valido_e_criado_e_retorna_201()
    {
        // Arrange
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub();
        var assetRepository = new FixedIncomeAssetRepositoryStub(asset);
        var useCase = new CreatePositionUseCase(positionRepository, assetRepository, new HolidayRepositoryStub(TestMarket.Holidays()), SemAtingirOTeto);
        var request = new CreatePositionRequest(asset.Id, 1_000m, new DateOnly(2025, 6, 1));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(201, response.StatusCode);
        Assert.NotNull(positionRepository.PositionAdicionada);
        Assert.Same(asset, positionRepository.AssetAdicionado);
        Assert.Equal(asset.Id, response.Data!.AssetId);
    }

    [Fact]
    public async Task Titulo_inexistente_retorna_404()
    {
        // Arrange
        var positionRepository = new PositionRepositoryStub();
        var assetRepository = new FixedIncomeAssetRepositoryStub(null);
        var useCase = new CreatePositionUseCase(positionRepository, assetRepository, new HolidayRepositoryStub(TestMarket.Holidays()), SemAtingirOTeto);
        var request = new CreatePositionRequest(Guid.NewGuid(), 1_000m, new DateOnly(2025, 6, 1));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(404, response.StatusCode);
        Assert.Null(positionRepository.PositionAdicionada);
    }

    [Fact]
    public async Task Aporte_fora_da_vigencia_do_titulo_retorna_400()
    {
        // Arrange
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub();
        var assetRepository = new FixedIncomeAssetRepositoryStub(asset);
        var useCase = new CreatePositionUseCase(positionRepository, assetRepository, new HolidayRepositoryStub(TestMarket.Holidays()), SemAtingirOTeto);
        var request = new CreatePositionRequest(asset.Id, 1_000m, asset.IssueDate.AddDays(-1));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Null(positionRepository.PositionAdicionada);
    }

    // B-02: calendário de 2020-01-01 a 2030-12-31, o mesmo período do seed de produção.
    private static IReadOnlyList<Holiday> Calendario2020A2030() =>
    [
        new Holiday(new DateOnly(2020, 1, 1), "Confraternização Universal"),
        new Holiday(new DateOnly(2030, 12, 25), "Natal")
    ];

    private static FixedIncomeAsset CriarTituloLongo()
    {
        return new FixedIncomeAsset(
            TestOwner.Id,
            "CDB Banco X", "Banco X", AssetType.Cdb, IndexType.PreFixed, 10m,
            new DateOnly(2019, 1, 1), new DateOnly(2032, 1, 1));
    }

    [Theory]
    [InlineData("2019-12-31")]
    [InlineData("2031-01-01")]
    [InlineData("2019-06-03")]
    [InlineData("2031-06-01")]
    public async Task Aporte_fora_do_periodo_coberto_pelo_calendario_retorna_400_com_a_data_e_o_periodo(string date)
    {
        // Arrange
        var asset = CriarTituloLongo();
        var positionRepository = new PositionRepositoryStub();
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset), new HolidayRepositoryStub(Calendario2020A2030()), SemAtingirOTeto);
        var request = new CreatePositionRequest(asset.Id, 1_000m, DateOnly.Parse(date));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal(
            "A data do depósito precisa estar entre 01/01/2020 e 31/12/2030.",
            response.Message);
        Assert.Null(positionRepository.PositionAdicionada);
    }

    [Theory]
    [InlineData("2020-01-01")]
    [InlineData("2030-12-31")]
    public async Task Aporte_nos_extremos_do_periodo_coberto_pelo_calendario_e_criado(string date)
    {
        // Arrange
        var asset = CriarTituloLongo();
        var positionRepository = new PositionRepositoryStub();
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset), new HolidayRepositoryStub(Calendario2020A2030()), SemAtingirOTeto);
        var request = new CreatePositionRequest(asset.Id, 1_000m, DateOnly.Parse(date));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(201, response.StatusCode);
        Assert.NotNull(positionRepository.PositionAdicionada);
    }

    [Fact]
    public async Task Aporte_sem_nenhum_feriado_cadastrado_retorna_400_e_nao_grava()
    {
        // Arrange
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub();
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset), new HolidayRepositoryStub([]), SemAtingirOTeto);
        var request = new CreatePositionRequest(asset.Id, 1_000m, new DateOnly(2025, 6, 1));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Null(positionRepository.PositionAdicionada);
    }

    // B-01: investedAmount numeric(18,2) aceita até 9999999999999999,99.
    [Fact]
    public async Task Aporte_no_ultimo_valor_que_cabe_na_coluna_e_criado()
    {
        // Arrange
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub();
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset), new HolidayRepositoryStub(TestMarket.Holidays()), SemAtingirOTeto);
        var request = new CreatePositionRequest(asset.Id, 9999999999999999.99m, new DateOnly(2025, 6, 1));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(201, response.StatusCode);
        Assert.Equal(9999999999999999.99m, response.Data!.InvestedAmount);
    }

    [Fact]
    public async Task Aporte_acima_do_limite_da_coluna_retorna_400_e_nao_grava()
    {
        // Arrange
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub();
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset), new HolidayRepositoryStub(TestMarket.Holidays()), SemAtingirOTeto);
        var request = new CreatePositionRequest(asset.Id, 10_000_000_000_000_000m, new DateOnly(2025, 6, 1));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Contains("O valor do depósito precisa ser menor que R$ 10.000.000.000.000.000.", response.Message);
        Assert.Null(positionRepository.PositionAdicionada);
    }

    [Fact]
    public async Task Disputa_de_concorrencia_retorna_409_com_mensagem_e_nao_altera_a_operacao()
    {
        // Arrange
        const string message = "Este investimento mudou enquanto você fazia a alteração. Abra-o de novo e repita.";
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub { ConcurrencyConflict = true };
        var useCase = new CreatePositionUseCase(positionRepository, new FixedIncomeAssetRepositoryStub(asset), new HolidayRepositoryStub(TestMarket.Holidays()), SemAtingirOTeto);

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, new CreatePositionRequest(asset.Id, 1_000m, new DateOnly(2025, 6, 1)));

        // Assert
        Assert.Equal(409, response.StatusCode);
        Assert.Equal(message, response.Message);
        Assert.Same(asset, positionRepository.AssetAdicionado);
    }

    // B-07
    [Fact]
    public async Task Aporte_com_mais_de_duas_casas_decimais_retorna_400_e_nao_grava()
    {
        // Arrange
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub();
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset), new HolidayRepositoryStub(TestMarket.Holidays()), SemAtingirOTeto);
        var request = new CreatePositionRequest(asset.Id, 10.999m, new DateOnly(2025, 6, 1));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Contains("2 casas decimais", response.Message);
        Assert.Null(positionRepository.PositionAdicionada);
    }

    // RN-22
    [Fact]
    public async Task Deposito_com_a_carteira_um_abaixo_do_teto_e_aceito()
    {
        // Arrange
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub { Count = Cap - 1 };
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset),
            new HolidayRepositoryStub(TestMarket.Holidays()), new PortfolioLimits(Cap));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, new CreatePositionRequest(asset.Id, 1_000m, new DateOnly(2025, 6, 1)));

        // Assert
        Assert.Equal(201, response.StatusCode);
        Assert.NotNull(positionRepository.PositionAdicionada);
    }

    [Theory]
    [InlineData(Cap)]
    [InlineData(Cap + 1)]
    public async Task Deposito_com_a_carteira_no_teto_ou_acima_dele_e_recusado(int count)
    {
        // Arrange
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub { Count = count };
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset),
            new HolidayRepositoryStub(TestMarket.Holidays()), new PortfolioLimits(Cap));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, new CreatePositionRequest(asset.Id, 1_000m, new DateOnly(2025, 6, 1)));

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Null(positionRepository.PositionAdicionada);
    }

    [Fact]
    public async Task Recusa_pelo_teto_fala_em_depositos_sem_apontar_campo_e_leva_a_contagem_e_a_chave_ao_log()
    {
        // Arrange
        var asset = CriarTitulo();
        var positionRepository = new PositionRepositoryStub { Count = 1_002 };
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset),
            new HolidayRepositoryStub(TestMarket.Holidays()), new PortfolioLimits(Cap));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, new CreatePositionRequest(asset.Id, 1_000m, new DateOnly(2025, 6, 1)));

        // Assert
        Assert.Equal("Sua carteira chegou ao limite de 1.000 depósitos e não aceita novos.", response.Message);
        Assert.Empty(response.Fields);
        Assert.Equal("A carteira tem 1002 depósitos e o teto em Portfolio:MaxPositions é 1000.", response.LogDetail);
    }

    [Fact]
    public async Task Deposito_em_investimento_inexistente_com_a_carteira_no_teto_responde_404()
    {
        // Arrange
        var positionRepository = new PositionRepositoryStub { Count = Cap };
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(null),
            new HolidayRepositoryStub(TestMarket.Holidays()), new PortfolioLimits(Cap));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, new CreatePositionRequest(Guid.NewGuid(), 1_000m, new DateOnly(2025, 6, 1)));

        // Assert
        Assert.Equal(404, response.StatusCode);
    }

    // Valor, vida do investimento e calendário: as três validações do depósito.
    [Theory]
    [InlineData("0", "2025-06-02", "O valor do depósito precisa ser maior que zero.")]
    [InlineData("1000", "2018-12-31",
        "A data do depósito precisa estar entre a emissão (01/01/2019) e o vencimento (01/01/2032) do investimento.")]
    [InlineData("1000", "2031-06-02", "A data do depósito precisa estar entre 01/01/2020 e 31/12/2030.")]
    public async Task Deposito_invalido_com_a_carteira_no_teto_responde_o_erro_de_validacao(
        string amount, string date, string message)
    {
        // Arrange
        var asset = CriarTituloLongo();
        var positionRepository = new PositionRepositoryStub { Count = Cap };
        var useCase = new CreatePositionUseCase(
            positionRepository, new FixedIncomeAssetRepositoryStub(asset),
            new HolidayRepositoryStub(Calendario2020A2030()), new PortfolioLimits(Cap));
        var request = new CreatePositionRequest(
            asset.Id, decimal.Parse(amount, CultureInfo.InvariantCulture), DateOnly.Parse(date));

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal(message, response.Message);
    }

    private sealed class HolidayRepositoryStub : IHolidayRepository
    {
        private readonly IEnumerable<Holiday> _holidays;

        public HolidayRepositoryStub(IEnumerable<Holiday> holidays)
        {
            _holidays = holidays;
        }

        public Task<IEnumerable<Holiday>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult(_holidays);
    }

    private sealed class FixedIncomeAssetRepositoryStub : IFixedIncomeAssetRepository
    {
        private readonly FixedIncomeAsset? _asset;

        public FixedIncomeAssetRepositoryStub(FixedIncomeAsset? asset)
        {
            _asset = asset;
        }

        public Task<IEnumerable<FixedIncomeAsset>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
            TestOwner.Expect(ownerId, Task.FromResult(Enumerable.Empty<FixedIncomeAsset>()));

        public Task<FixedIncomeAsset?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default) => TestOwner.Expect(ownerId, Task.FromResult(_asset));

        public Task AddAsync(FixedIncomeAsset asset) => Task.CompletedTask;

        public Task UpdateAsync(FixedIncomeAsset asset) => Task.CompletedTask;

        public Task DeleteAsync(FixedIncomeAsset asset) => Task.CompletedTask;
    }

    private sealed class PositionRepositoryStub : IPositionRepository
    {
        public Position? PositionAdicionada { get; private set; }
        public FixedIncomeAsset? AssetAdicionado { get; private set; }
        public bool ConcurrencyConflict { get; init; }
        public int Count { get; init; }

        public Task<IEnumerable<Position>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default) => TestOwner.Expect(ownerId, Task.FromResult(Enumerable.Empty<Position>()));

        public Task<Position?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default) => TestOwner.Expect(ownerId, Task.FromResult<Position?>(null));

        public Task<IEnumerable<Position>> GetByAssetIdAsync(Guid ownerId, Guid assetId, CancellationToken cancellationToken = default) =>
            TestOwner.Expect(ownerId, Task.FromResult(Enumerable.Empty<Position>()));

        public Task<int> CountAsync(Guid ownerId, CancellationToken cancellationToken = default) => TestOwner.Expect(ownerId, Task.FromResult(Count));

        public Task AddAsync(Position position, FixedIncomeAsset asset)
        {
            PositionAdicionada = position;
            AssetAdicionado = asset;
            if (ConcurrencyConflict)
            {
                throw new FixedIncome.Application.Common.ConcurrencyConflictException();
            }
            return Task.CompletedTask;
        }
    }
}
