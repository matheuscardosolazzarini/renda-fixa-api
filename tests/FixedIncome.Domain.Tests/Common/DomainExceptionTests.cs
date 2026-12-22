using FixedIncome.Domain.Common;

namespace FixedIncome.Domain.Tests.Common;

public class DomainExceptionTests
{
    [Fact]
    public void Excecao_sem_campos_tem_lista_vazia_e_nao_e_cotacao_ausente()
    {
        // Arrange
        var message = "Mensagem.";

        // Act
        var exception = new DomainException(message);

        // Assert
        Assert.NotNull(exception.Fields);
        Assert.Empty(exception.Fields);
        Assert.Null(exception.Detail);
        Assert.False(exception.IsMissingRate);
    }

    [Fact]
    public void ToString_traz_o_detalhe_quando_houver()
    {
        // Arrange
        var exception = new DomainException("Mensagem.", "Depósito 42 sem cotação.");

        // Act
        var text = exception.ToString();

        // Assert
        Assert.Contains("Mensagem.", text);
        Assert.Contains("Depósito 42 sem cotação.", text);
    }

    [Fact]
    public void ToString_sem_detalhe_e_o_da_excecao_comum()
    {
        // Arrange
        var exception = new DomainException("Mensagem.");

        // Act
        var text = exception.ToString();

        // Assert
        Assert.Equal($"{typeof(DomainException).FullName}: Mensagem.", text);
    }
}
