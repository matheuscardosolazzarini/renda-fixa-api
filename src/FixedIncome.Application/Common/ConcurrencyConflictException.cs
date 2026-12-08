namespace FixedIncome.Application.Common;

public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException() : base("O título foi alterado por outra requisição. Consulte-o de novo e repita a operação.")
    {
    }
}
