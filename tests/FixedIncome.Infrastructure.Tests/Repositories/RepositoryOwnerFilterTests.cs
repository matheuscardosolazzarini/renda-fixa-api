using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Infrastructure.Repositories;
using FixedIncome.Tests.Shared;

namespace FixedIncome.Infrastructure.Tests.Repositories;

// RN-26: cada leitura e a contagem, com dados de duas contas no mesmo banco. A gravação usa um
// contexto e a leitura outro, para o filtro ser o da consulta e não o do change tracker.
[Collection("PostgreSQL")]
public class RepositoryOwnerFilterTests(PostgreSqlFixture fixture) : RepositoryTestBase(fixture)
{
    private static readonly Guid OtherOwner = new("8f3e1c74-9d2a-4b6e-a105-7c4d2e9b6f13");

    [Fact]
    public async Task Lista_de_titulos_traz_so_os_da_conta()
    {
        // Arrange
        var (mine, other) = await GravarDuasCarteirasAsync();
        var repository = new FixedIncomeAssetRepository(CriarContexto());

        // Act
        var minhas = await repository.GetAllAsync(TestOwner.Id);
        var dela = await repository.GetAllAsync(OtherOwner);

        // Assert
        Assert.Equal([mine.Asset.Id], minhas.Select(a => a.Id));
        Assert.Equal([other.Asset.Id], dela.Select(a => a.Id));
    }

    [Fact]
    public async Task Titulo_de_outra_conta_nao_e_recuperado_por_id()
    {
        // Arrange
        var (mine, other) = await GravarDuasCarteirasAsync();
        var repository = new FixedIncomeAssetRepository(CriarContexto());

        // Act
        var own = await repository.GetByIdAsync(TestOwner.Id, mine.Asset.Id);
        var foreign = await repository.GetByIdAsync(TestOwner.Id, other.Asset.Id);

        // Assert
        Assert.Equal(mine.Asset.Id, own?.Id);
        Assert.Null(foreign);
    }

    [Fact]
    public async Task Lista_de_aportes_traz_so_os_dos_titulos_da_conta()
    {
        // Arrange
        var (mine, other) = await GravarDuasCarteirasAsync();
        var repository = new PositionRepository(CriarContexto());

        // Act
        var minhas = await repository.GetAllAsync(TestOwner.Id);
        var dela = await repository.GetAllAsync(OtherOwner);

        // Assert
        Assert.Equal([mine.Position.Id], minhas.Select(p => p.Id));
        Assert.Equal(other.Positions.Select(p => p.Id).Order(), dela.Select(p => p.Id).Order());
    }

    [Fact]
    public async Task Aporte_de_outra_conta_nao_e_recuperado_por_id()
    {
        // Arrange
        var (mine, other) = await GravarDuasCarteirasAsync();
        var repository = new PositionRepository(CriarContexto());

        // Act
        var own = await repository.GetByIdAsync(TestOwner.Id, mine.Position.Id);
        var foreign = await repository.GetByIdAsync(TestOwner.Id, other.Position.Id);

        // Assert
        Assert.Equal(mine.Position.Id, own?.Id);
        Assert.Null(foreign);
    }

    [Fact]
    public async Task Aportes_de_um_titulo_de_outra_conta_nao_sao_listados()
    {
        // Arrange
        var (mine, other) = await GravarDuasCarteirasAsync();
        var repository = new PositionRepository(CriarContexto());

        // Act
        var own = await repository.GetByAssetIdAsync(TestOwner.Id, mine.Asset.Id);
        var foreign = await repository.GetByAssetIdAsync(TestOwner.Id, other.Asset.Id);

        // Assert
        Assert.Equal([mine.Position.Id], own.Select(p => p.Id));
        Assert.Empty(foreign);
    }

    [Fact]
    public async Task Contagem_de_aportes_e_a_da_conta()
    {
        // Arrange
        await GravarDuasCarteirasAsync();
        var repository = new PositionRepository(CriarContexto());

        // Act
        var minhas = await repository.CountAsync(TestOwner.Id);
        var dela = await repository.CountAsync(OtherOwner);
        var nenhuma = await repository.CountAsync(Guid.NewGuid());

        // Assert
        Assert.Equal(1, minhas);
        Assert.Equal(2, dela);
        Assert.Equal(0, nenhuma);
    }

    // Uma conta com um aporte e a outra com dois, para uma contagem trocada aparecer.
    private async Task<(Carteira Mine, Carteira Other)> GravarDuasCarteirasAsync()
    {
        return (await GravarAsync(TestOwner.Id, 1), await GravarAsync(OtherOwner, 2));
    }

    private async Task<Carteira> GravarAsync(Guid ownerId, int deposits)
    {
        var asset = new FixedIncomeAsset(
            ownerId, "CDB Banco X", "Banco X", AssetType.Cdb, IndexType.PreFixed, 12m,
            new DateOnly(2025, 1, 1), new DateOnly(2027, 1, 1));
        await new FixedIncomeAssetRepository(Context).AddAsync(asset);
        var positions = new List<Position>();

        for (var index = 0; index < deposits; index++)
        {
            var position = new Position(asset, 1_000m, new DateOnly(2025, 6, 1));
            await new PositionRepository(Context).AddAsync(position, asset);
            positions.Add(position);
        }

        return new Carteira(asset, positions);
    }

    private sealed record Carteira(FixedIncomeAsset Asset, List<Position> Positions)
    {
        public Position Position => Positions[0];
    }
}
