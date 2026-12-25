using FixedIncome.Domain.Entities;
using FixedIncome.Infrastructure.Repositories;
using FixedIncome.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FixedIncome.Infrastructure.Tests.Repositories;

// Cada teste grava com um contexto e lê com outro: assim a leitura passa pelo banco e não pelo
// change tracker do contexto que gravou.
[Collection("PostgreSQL")]
public class PositionRepositoryTests(PostgreSqlFixture fixture) : RepositoryTestBase(fixture)
{
    // SQLSTATE 23503 = foreign_key_violation
    private const string ForeignKeyViolation = "23503";

    [Fact]
    public async Task Aporte_persistido_e_recuperado_por_id()
    {
        // Arrange
        var asset = CriarTitulo();
        Context.FixedIncomeAssets.Add(asset);
        await Context.SaveChangesAsync();
        var position = new Position(asset, 1_000m, new DateOnly(2025, 6, 1));
        await new PositionRepository(Context).AddAsync(position, asset);
        using var contextoDeLeitura = CriarContexto();

        // Act
        var result = await new PositionRepository(contextoDeLeitura).GetByIdAsync(TestOwner.Id, position.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(position.Id, result!.Id);
        Assert.Equal(position.InvestedAmount, result.InvestedAmount);
    }

    [Fact]
    public async Task Listar_por_titulo_retorna_apenas_os_aportes_daquele_titulo()
    {
        // Arrange
        var assetComAporte = CriarTitulo();
        var assetSemAporte = CriarTitulo();
        Context.FixedIncomeAssets.AddRange(assetComAporte, assetSemAporte);
        await Context.SaveChangesAsync();
        var position = new Position(assetComAporte, 1_000m, new DateOnly(2025, 6, 1));
        await new PositionRepository(Context).AddAsync(position, assetComAporte);
        using var contextoDeLeitura = CriarContexto();

        // Act
        var result = (await new PositionRepository(contextoDeLeitura).GetByAssetIdAsync(TestOwner.Id, assetComAporte.Id)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal(position.Id, result[0].Id);
    }

    [Fact]
    public async Task Listar_por_titulo_sem_aportes_retorna_colecao_vazia()
    {
        // Arrange
        var asset = CriarTitulo();
        Context.FixedIncomeAssets.Add(asset);
        await Context.SaveChangesAsync();
        using var contextoDeLeitura = CriarContexto();

        // Act
        var result = await new PositionRepository(contextoDeLeitura).GetByAssetIdAsync(TestOwner.Id, asset.Id);

        // Assert
        Assert.Empty(result);
    }

    // RN-22: o teto é da carteira inteira, não de cada título.
    [Fact]
    public async Task Contagem_de_aportes_soma_os_de_todos_os_titulos()
    {
        // Arrange
        var asset = CriarTitulo();
        var outroAsset = CriarTitulo("CDB Banco Z");
        Context.FixedIncomeAssets.AddRange(asset, outroAsset);
        await Context.SaveChangesAsync();
        var repositoryDeEscrita = new PositionRepository(Context);
        await repositoryDeEscrita.AddAsync(new Position(asset, 1_000m, new DateOnly(2025, 6, 1)), asset);
        await repositoryDeEscrita.AddAsync(new Position(asset, 1_000m, new DateOnly(2025, 6, 2)), asset);
        await repositoryDeEscrita.AddAsync(new Position(outroAsset, 1_000m, new DateOnly(2025, 6, 3)), outroAsset);
        using var contextoDeLeitura = CriarContexto();

        // Act
        var result = await new PositionRepository(contextoDeLeitura).CountAsync(TestOwner.Id);

        // Assert
        Assert.Equal(3, result);
    }

    [Fact]
    public async Task Contagem_de_aportes_de_carteira_vazia_e_zero()
    {
        // Arrange
        var repository = new PositionRepository(Context);

        // Act
        var result = await repository.CountAsync(TestOwner.Id);

        // Assert
        Assert.Equal(0, result);
    }

    // D-12: a ordem do consolidado, o aporte mais recente primeiro. Os aportes de outro título não
    // entram, mesmo com datas no meio do intervalo.
    [Fact]
    public async Task Listar_por_titulo_retorna_os_aportes_do_mais_recente_para_o_mais_antigo()
    {
        // Arrange
        var asset = CriarTitulo();
        var outroAsset = CriarTitulo("CDB Banco Z");
        Context.FixedIncomeAssets.AddRange(asset, outroAsset);
        await Context.SaveChangesAsync();
        var repositoryDeEscrita = new PositionRepository(Context);
        var positionAntiga = new Position(asset, 1_000m, new DateOnly(2025, 1, 10));
        var positionRecente = new Position(asset, 1_000m, new DateOnly(2025, 6, 1));
        var positionIntermediaria = new Position(asset, 1_000m, new DateOnly(2025, 3, 15));
        await repositoryDeEscrita.AddAsync(positionAntiga, asset);
        await repositoryDeEscrita.AddAsync(positionRecente, asset);
        await repositoryDeEscrita.AddAsync(new Position(outroAsset, 1_000m, new DateOnly(2025, 4, 1)), outroAsset);
        await repositoryDeEscrita.AddAsync(positionIntermediaria, asset);
        using var contextoDeLeitura = CriarContexto();

        // Act
        var result = (await new PositionRepository(contextoDeLeitura).GetByAssetIdAsync(TestOwner.Id, asset.Id)).ToList();

        // Assert
        Assert.Equal(
            new[] { positionRecente.Id, positionIntermediaria.Id, positionAntiga.Id },
            result.Select(p => p.Id));
    }

    [Fact]
    public async Task Listar_todos_retorna_aportes_ordenados_por_data_de_aporte_decrescente()
    {
        // Arrange
        var asset = CriarTitulo();
        Context.FixedIncomeAssets.Add(asset);
        await Context.SaveChangesAsync();
        var repositoryDeEscrita = new PositionRepository(Context);
        var positionAntiga = new Position(asset, 1_000m, new DateOnly(2025, 1, 10));
        var positionRecente = new Position(asset, 1_000m, new DateOnly(2025, 6, 1));
        var positionIntermediaria = new Position(asset, 1_000m, new DateOnly(2025, 3, 15));
        await repositoryDeEscrita.AddAsync(positionAntiga, asset);
        await repositoryDeEscrita.AddAsync(positionRecente, asset);
        await repositoryDeEscrita.AddAsync(positionIntermediaria, asset);
        using var contextoDeLeitura = CriarContexto();

        // Act
        var result = (await new PositionRepository(contextoDeLeitura).GetAllAsync(TestOwner.Id)).ToList();

        // Assert
        Assert.Equal(
            new[] { positionRecente.Id, positionIntermediaria.Id, positionAntiga.Id },
            result.Select(p => p.Id));
    }

    [Fact]
    public async Task Aporte_de_titulo_inexistente_e_recusado_pela_chave_estrangeira()
    {
        // Arrange
        // O título nunca é gravado: a Position só guarda o AssetId, e o banco não encontra o pai.
        var tituloNaoPersistido = CriarTitulo();
        var position = new Position(tituloNaoPersistido, 1_000m, new DateOnly(2025, 6, 1));

        // Act
        // Grava diretamente pelo contexto para provar que a chave estrangeira do banco rejeita o aporte.
        Context.Positions.Add(position);
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => Context.SaveChangesAsync());

        // Assert
        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(ForeignKeyViolation, postgres.SqlState);
        using var contextoDeLeitura = CriarContexto();
        Assert.Empty(await new PositionRepository(contextoDeLeitura).GetAllAsync(TestOwner.Id));
    }

    [Fact]
    public async Task Remover_titulo_que_tem_aportes_e_recusado_e_o_titulo_continua_gravado()
    {
        // Arrange
        // DeleteBehavior.Restrict: o banco não apaga o título em cascata nem deixa o aporte órfão.
        var asset = CriarTitulo();
        Context.FixedIncomeAssets.Add(asset);
        await Context.SaveChangesAsync();
        await new PositionRepository(Context).AddAsync(new Position(asset, 1_000m, new DateOnly(2025, 6, 1)), asset);

        using var contextoDeRemocao = CriarContexto();
        var repositoryDeRemocao = new FixedIncomeAssetRepository(contextoDeRemocao);
        var carregado = await repositoryDeRemocao.GetByIdAsync(TestOwner.Id, asset.Id);

        // Act
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => repositoryDeRemocao.DeleteAsync(carregado!));

        // Assert
        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(ForeignKeyViolation, postgres.SqlState);
        using var contextoDeLeitura = CriarContexto();
        Assert.NotNull(await new FixedIncomeAssetRepository(contextoDeLeitura).GetByIdAsync(TestOwner.Id, asset.Id));
        Assert.Single(await new PositionRepository(contextoDeLeitura).GetByAssetIdAsync(TestOwner.Id, asset.Id));
    }

    [Fact]
    public async Task Aporte_faz_ida_e_volta_pelo_banco_sem_perder_valor_e_data()
    {
        // Arrange
        // 16 dígitos inteiros e 2 decimais: o limite de numeric(18,2) da coluna invested_amount.
        const decimal valor = 9_999_999_999_999_999.99m;
        var asset = CriarTitulo();
        Context.FixedIncomeAssets.Add(asset);
        await Context.SaveChangesAsync();
        var position = new Position(asset, valor, new DateOnly(2025, 2, 28));
        await new PositionRepository(Context).AddAsync(position, asset);
        using var contextoDeLeitura = CriarContexto();

        // Act
        var result = await new PositionRepository(contextoDeLeitura).GetByIdAsync(TestOwner.Id, position.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(valor, result!.InvestedAmount);
        Assert.Equal(new DateOnly(2025, 2, 28), result.ApplicationDate);
        Assert.Equal(asset.Id, result.AssetId);
    }

    [Fact]
    public async Task Aporte_grava_valor_e_data_no_formato_esperado_da_coluna()
    {
        // Arrange
        var asset = CriarTitulo();
        Context.FixedIncomeAssets.Add(asset);
        await Context.SaveChangesAsync();
        var position = new Position(asset, 9_999_999_999_999_999.99m, new DateOnly(2025, 2, 28));
        await new PositionRepository(Context).AddAsync(position, asset);
        using var contextoDeLeitura = CriarContexto();

        // Act
        var valor = await contextoDeLeitura.Database
            .SqlQuery<string>($"SELECT invested_amount::text AS \"Value\" FROM position WHERE id = {position.Id}")
            .SingleAsync();
        var data = await contextoDeLeitura.Database
            .SqlQuery<string>($"SELECT application_date::text AS \"Value\" FROM position WHERE id = {position.Id}")
            .SingleAsync();

        // Assert
        Assert.Equal("9999999999999999.99", valor);
        Assert.Equal("2025-02-28", data);
    }
}
