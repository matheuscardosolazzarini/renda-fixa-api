namespace FixedIncome.Application.Tests;

// RN-26: a conta dona dos investimentos montados nos testes.
internal static class TestOwner
{
    public static readonly Guid Id = new("2a9d6f10-5b7c-4e83-9c1a-0f4e8b2d7a36");

    // Os dublês dos repositórios conferem o dono recebido: uma troca de ownerId por id derruba o teste.
    public static T Expect<T>(Guid ownerId, T value)
    {
        Assert.Equal(Id, ownerId);
        return value;
    }
}
