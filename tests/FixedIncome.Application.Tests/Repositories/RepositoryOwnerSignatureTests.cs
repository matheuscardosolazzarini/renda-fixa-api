using System.Reflection;
using FixedIncome.Application.Repositories;

namespace FixedIncome.Application.Tests.Repositories;

// RN-26: uma leitura sem dono não pode nascer por descuido. Leitura é tudo que devolve algo; as
// gravações devolvem só Task e recebem a entidade.
public class RepositoryOwnerSignatureTests
{
    [Theory]
    [InlineData(typeof(IFixedIncomeAssetRepository))]
    [InlineData(typeof(IPositionRepository))]
    public void Toda_leitura_da_carteira_exige_o_dono_como_primeiro_parametro(Type repository)
    {
        // Act
        var reads = repository.GetMethods().Where(method => method.ReturnType != typeof(Task)).ToList();

        // Assert
        Assert.NotEmpty(reads);
        Assert.All(reads, AssertOwnerFirst);
    }

    private static void AssertOwnerFirst(MethodInfo read)
    {
        var first = read.GetParameters().FirstOrDefault();
        Assert.True(
            first is not null && first.ParameterType == typeof(Guid) && first.Name == "ownerId" && !first.HasDefaultValue,
            $"{read.DeclaringType!.Name}.{read.Name} precisa começar com 'Guid ownerId', sem valor padrão.");
    }
}
