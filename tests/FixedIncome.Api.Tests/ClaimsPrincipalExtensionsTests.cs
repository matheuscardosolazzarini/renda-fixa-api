using System.Security.Claims;
using FixedIncome.Api.Authentication;

namespace FixedIncome.Api.Tests;

// D-5: a conta é o sub do token. Sem ele, quem chamou errou, e o dono não pode ficar vazio.
public class ClaimsPrincipalExtensionsTests
{
    [Fact]
    public void A_conta_e_lida_do_sub()
    {
        // Arrange
        var account = Guid.NewGuid();
        var principal = Principal(new Claim("sub", account.ToString()));

        // Act
        var result = principal.GetAccountId();

        // Assert
        Assert.Equal(account, result);
    }

    [Fact]
    public void Pessoa_sem_login_nao_tem_conta()
    {
        // Arrange
        var principal = new ClaimsPrincipal(new ClaimsIdentity());

        // Act
        Func<object> act = () => principal.GetAccountId();

        // Assert
        Assert.Throws<InvalidOperationException>(act);
    }

    [Theory]
    [InlineData("sub", "abc")]
    [InlineData("sub", "00000000-0000-0000-0000-000000000000")]
    [InlineData("SUB", "7c1f0e52-3a4b-4e0d-9b8a-2d5c6f1a9e01")]
    [InlineData("nameid", "7c1f0e52-3a4b-4e0d-9b8a-2d5c6f1a9e01")]
    public void Sem_um_sub_que_seja_uma_conta_falha(string type, string value)
    {
        // Arrange
        var principal = Principal(new Claim(type, value));

        // Act
        Func<object> act = () => principal.GetAccountId();

        // Assert
        Assert.Throws<InvalidOperationException>(act);
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "teste"));
}
