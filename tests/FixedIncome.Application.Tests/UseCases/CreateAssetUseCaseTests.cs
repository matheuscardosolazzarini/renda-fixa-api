using FixedIncome.Application.DTOs;
using FixedIncome.Application.Repositories;
using FixedIncome.Application.UseCases;
using FixedIncome.Domain.Entities;

namespace FixedIncome.Application.Tests.UseCases;

public class CreateAssetUseCaseTests
{
    private static CreateAssetRequest CriarRequestValido()
    {
        return new CreateAssetRequest(
            "CDB Banco X", "Banco X", "Cdb", "PreFixed", 12m,
            new DateOnly(2025, 1, 1), new DateOnly(2027, 1, 1));
    }

    [Fact]
    public async Task Titulo_valido_e_criado_e_retorna_201()
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var request = CriarRequestValido();

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(201, response.StatusCode);
        Assert.True(response.Success);
        Assert.NotNull(repository.AssetAdicionado);
        Assert.Equal("CDB Banco X", response.Data!.Name);
    }

    [Fact]
    public async Task Titulo_e_criado_para_a_conta_que_pediu_o_cadastro()
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var ownerId = Guid.NewGuid();

        // Act
        await useCase.ExecuteAsync(ownerId, CriarRequestValido());

        // Assert
        Assert.Equal(ownerId, repository.AssetAdicionado!.OwnerId);
    }

    [Fact]
    public async Task AssetType_invalido_retorna_400()
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var request = CriarRequestValido() with { AssetType = "Inexistente" };

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Null(repository.AssetAdicionado);
    }

    [Fact]
    public async Task IndexType_invalido_retorna_400()
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var request = CriarRequestValido() with { IndexType = "Inexistente" };

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Null(repository.AssetAdicionado);
    }

    [Fact]
    public async Task Violacao_de_invariante_do_dominio_retorna_400()
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var request = CriarRequestValido() with { Rate = 0m };

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Null(repository.AssetAdicionado);
    }

    // RN-21: o nome de um valor por vez; lista e número não passam pelo conversor do enum.
    [Theory]
    [InlineData("Lci,Lca", "PreFixed", "assetType")]
    [InlineData("1", "PreFixed", "assetType")]
    [InlineData("Cdb", "Cdi,Ipca", "indexType")]
    [InlineData("Cdb", "+1", "indexType")]
    public async Task Lista_ou_numero_no_tipo_retorna_400_sem_gravar(string assetType, string indexType, string field)
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var request = CriarRequestValido() with { AssetType = assetType, IndexType = indexType };

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal([field], response.Fields);
        Assert.Null(repository.AssetAdicionado);
    }

    [Theory]
    [InlineData("PreFixed", 100)]
    [InlineData("Ipca", 100)]
    [InlineData("Cdi", 500)]
    public async Task Taxa_no_teto_do_indexador_cria_o_titulo_e_retorna_201(string indexType, decimal rate)
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var request = CriarRequestValido() with { IndexType = indexType, Rate = rate };

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(201, response.StatusCode);
        Assert.Equal(rate, response.Data!.Rate);
    }

    [Theory]
    [InlineData("PreFixed", 100.000001)]
    [InlineData("Ipca", 100.000001)]
    [InlineData("Cdi", 500.000001)]
    public async Task Taxa_acima_do_teto_do_indexador_retorna_400_sem_gravar(string indexType, decimal rate)
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var request = CriarRequestValido() with { IndexType = indexType, Rate = rate };

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Null(repository.AssetAdicionado);
    }

    [Theory]
    [InlineData("1000000000000")]
    [InlineData("1000000000000000")]
    public async Task Taxa_acima_do_limite_da_coluna_retorna_400_e_nao_grava(string rate)
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var request = CriarRequestValido() with { Rate = decimal.Parse(rate) };

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal("A taxa pode ser no máximo 100% ao ano.", response.Message);
        Assert.Null(repository.AssetAdicionado);
    }

    // B-07
    [Fact]
    public async Task Taxa_com_mais_de_seis_casas_decimais_retorna_400_e_nao_grava()
    {
        // Arrange
        var repository = new FixedIncomeAssetRepositoryStub();
        var useCase = new CreateAssetUseCase(repository);
        var request = CriarRequestValido() with { Rate = 12.123456789m };

        // Act
        var response = await useCase.ExecuteAsync(TestOwner.Id, request);

        // Assert
        Assert.Equal(400, response.StatusCode);
        Assert.Equal("A taxa pode ter no máximo 6 casas decimais.", response.Message);
        Assert.Null(repository.AssetAdicionado);
    }

    private sealed class FixedIncomeAssetRepositoryStub : IFixedIncomeAssetRepository
    {
        public FixedIncomeAsset? AssetAdicionado { get; private set; }

        public Task<IEnumerable<FixedIncomeAsset>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
            TestOwner.Expect(ownerId, Task.FromResult(Enumerable.Empty<FixedIncomeAsset>()));

        public Task<FixedIncomeAsset?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default) => TestOwner.Expect(ownerId, Task.FromResult<FixedIncomeAsset?>(null));

        public Task AddAsync(FixedIncomeAsset asset)
        {
            AssetAdicionado = asset;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(FixedIncomeAsset asset) => Task.CompletedTask;

        public Task DeleteAsync(FixedIncomeAsset asset) => Task.CompletedTask;
    }
}
