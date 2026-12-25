using FixedIncome.Application;
using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.UseCases;
using FixedIncome.Domain.Entities;
using FixedIncome.Infrastructure;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Infrastructure.Repositories;
using FixedIncome.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FixedIncome.Infrastructure.Tests.Repositories;

[Collection("PostgreSQL")]
public class AssetConcurrencyTests(PostgreSqlFixture fixture) : RepositoryTestBase(fixture)
{
    private static readonly DateOnly ApplyDate = new(2025, 6, 1);
    private const string ConflictMessage = "Este investimento mudou enquanto você fazia a alteração. Abra-o de novo e repita.";

    [Fact]
    public async Task Aporte_gravado_antes_faz_com_que_alteracao_concorrente_seja_recusada()
    {
        // Arrange
        var asset = CriarTitulo();
        await new FixedIncomeAssetRepository(Context).AddAsync(asset);
        using var ctxUpdate = CriarContexto();
        using var ctxPosition = CriarContexto();
        var updateAsset = await new FixedIncomeAssetRepository(ctxUpdate).GetByIdAsync(TestOwner.Id, asset.Id);
        var positionAsset = await new FixedIncomeAssetRepository(ctxPosition).GetByIdAsync(TestOwner.Id, asset.Id);
        await new PositionRepository(ctxPosition).AddAsync(new Position(positionAsset!, 1000m, ApplyDate), positionAsset!);
        updateAsset!.Update(asset.Name, asset.Issuer, asset.Rate, ApplyDate.AddDays(1), asset.MaturityDate, false);

        // Act
        var exception = await Assert.ThrowsAsync<ConcurrencyConflictException>(() => new FixedIncomeAssetRepository(ctxUpdate).UpdateAsync(updateAsset));

        // Assert
        Assert.Equal(ConflictMessage, exception.Message);
        using var verify = CriarContexto();
        var savedAsset = await new FixedIncomeAssetRepository(verify).GetByIdAsync(TestOwner.Id, asset.Id);
        var positions = await new PositionRepository(verify).GetByAssetIdAsync(TestOwner.Id, asset.Id);
        Assert.Single(positions);
        Assert.All(positions, p => Assert.InRange(p.ApplicationDate, savedAsset!.IssueDate, savedAsset.MaturityDate));
    }

    [Fact]
    public async Task Alteracao_gravada_antes_recusa_aporte_lido_com_versao_anterior()
    {
        // Arrange
        var asset = CriarTitulo();
        await new FixedIncomeAssetRepository(Context).AddAsync(asset);
        using var ctxUpdate = CriarContexto();
        using var ctxPosition = CriarContexto();
        var updateRepo = new FixedIncomeAssetRepository(ctxUpdate);
        var positionRepo = new FixedIncomeAssetRepository(ctxPosition);
        var updateAsset = await updateRepo.GetByIdAsync(TestOwner.Id, asset.Id);
        var positionAsset = await positionRepo.GetByIdAsync(TestOwner.Id, asset.Id);
        updateAsset!.Update(asset.Name, asset.Issuer, asset.Rate, ApplyDate.AddDays(1), asset.MaturityDate, false);
        await updateRepo.UpdateAsync(updateAsset);

        // Act
        var exception = await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            new PositionRepository(ctxPosition).AddAsync(new Position(positionAsset!, 1000m, ApplyDate), positionAsset!));

        // Assert
        Assert.Equal(ConflictMessage, exception.Message);
        using var verify = CriarContexto();
        Assert.Empty(await new PositionRepository(verify).GetByAssetIdAsync(TestOwner.Id, asset.Id));
    }

    [Fact]
    public async Task Segundo_aporte_com_versao_antiga_e_recusado()
    {
        // Arrange
        var asset = CriarTitulo();
        await new FixedIncomeAssetRepository(Context).AddAsync(asset);
        using var first = CriarContexto();
        using var second = CriarContexto();
        var firstAsset = await new FixedIncomeAssetRepository(first).GetByIdAsync(TestOwner.Id, asset.Id);
        var secondAsset = await new FixedIncomeAssetRepository(second).GetByIdAsync(TestOwner.Id, asset.Id);
        var repository = new PositionRepository(first);
        var otherRepository = new PositionRepository(second);

        // Act
        await repository.AddAsync(new Position(firstAsset!, 1000m, ApplyDate), firstAsset!);
        var exception = await Assert.ThrowsAsync<ConcurrencyConflictException>(() => otherRepository.AddAsync(new Position(secondAsset!, 2000m, ApplyDate), secondAsset!));

        // Assert
        Assert.Equal(ConflictMessage, exception.Message);
        using var verify = CriarContexto();
        Assert.Single(await new PositionRepository(verify).GetByAssetIdAsync(TestOwner.Id, asset.Id));
    }

    [Fact]
    public async Task Aporte_com_titulo_nao_rastreado_e_rejeitado()
    {
        // Arrange
        var asset = CriarTitulo();
        var repository = new PositionRepository(Context);
        var position = new Position(asset, 1000m, ApplyDate);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => repository.AddAsync(position, asset));

        // Assert
        Assert.Contains("mesmo contexto", exception.Message);
    }

    [Fact]
    public async Task Aporte_com_titulo_removido_entre_leitura_e_gravacao_e_recusado_sem_persistir()
    {
        // Arrange
        var asset = CriarTitulo();
        await new FixedIncomeAssetRepository(Context).AddAsync(asset);
        using var contextPosition = CriarContexto();
        using var contextDelete = CriarContexto();
        var positionAsset = await new FixedIncomeAssetRepository(contextPosition).GetByIdAsync(TestOwner.Id, asset.Id);
        var deleteAsset = await new FixedIncomeAssetRepository(contextDelete).GetByIdAsync(TestOwner.Id, asset.Id);
        await new FixedIncomeAssetRepository(contextDelete).DeleteAsync(deleteAsset!);
        var position = new Position(positionAsset!, 1000m, ApplyDate);

        // Act
        var exception = await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            new PositionRepository(contextPosition).AddAsync(position, positionAsset!));

        // Assert
        Assert.Equal(ConflictMessage, exception.Message);
        using var verify = CriarContexto();
        Assert.Empty(await new PositionRepository(verify).GetByAssetIdAsync(TestOwner.Id, asset.Id));
    }

    [Fact]
    public async Task Remocao_de_titulo_lido_no_mesmo_contexto_funciona()
    {
        // Arrange
        var asset = CriarTitulo();
        await new FixedIncomeAssetRepository(Context).AddAsync(asset);
        var repository = new FixedIncomeAssetRepository(Context);
        var tracked = await repository.GetByIdAsync(TestOwner.Id, asset.Id);

        // Act
        await repository.DeleteAsync(tracked!);

        // Assert
        Assert.Null(await repository.GetByIdAsync(TestOwner.Id, asset.Id));
    }

    [Fact]
    public async Task Disputas_paralelas_preservam_a_vigencia_em_vinte_rodadas()
    {
        // Arrange
        await AdicionarCalendarioAsync();
        var services = new ServiceCollection();
        services.AddApplication();
        services.AddSingleton(new PortfolioLimits(1_000));
        services.AddInfrastructure(Context.Database.GetConnectionString()!);
        using var provider = services.BuildServiceProvider();

        // Act
        for (var round = 0; round < 20; round++)
        {
            var asset = CriarTitulo($"CDB disputa {round}");
            await new FixedIncomeAssetRepository(Context).AddAsync(asset);
            var update = Task.Run(async () =>
            {
                using var scope = provider.CreateScope();
                var useCase = scope.ServiceProvider.GetRequiredService<IUpdateAssetUseCase>();
                return await useCase.ExecuteAsync(TestOwner.Id, asset.Id, new UpdateAssetRequest(asset.Name, asset.Issuer, asset.Rate, ApplyDate.AddDays(1), asset.MaturityDate));
            });
            var create = Task.Run(async () =>
            {
                using var scope = provider.CreateScope();
                var useCase = scope.ServiceProvider.GetRequiredService<ICreatePositionUseCase>();
                return await useCase.ExecuteAsync(TestOwner.Id, new CreatePositionRequest(asset.Id, 1000m, ApplyDate));
            });
            await Task.WhenAll(update, create);

            // Assert: a invariante de vigÃªncia Ã© conferida a cada rodada da disputa.
            using var verify = CriarContexto();
            var saved = await new FixedIncomeAssetRepository(verify).GetByIdAsync(TestOwner.Id, asset.Id);
            var positions = await new PositionRepository(verify).GetByAssetIdAsync(TestOwner.Id, asset.Id);
            Assert.All(positions, p => Assert.InRange(p.ApplicationDate, saved!.IssueDate, saved.MaturityDate));
        }
    }

    private async Task AdicionarCalendarioAsync()
    {
        if (!await Context.Holidays.AnyAsync())
        {
            Context.Holidays.AddRange(new Holiday(new DateOnly(2020, 1, 1), "Ano Novo"), new Holiday(new DateOnly(2030, 12, 25), "Natal"));
            await Context.SaveChangesAsync();
        }
    }
}
