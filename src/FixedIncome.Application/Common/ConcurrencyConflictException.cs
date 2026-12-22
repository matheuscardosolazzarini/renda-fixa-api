namespace FixedIncome.Application.Common;

public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException() : base("Este investimento mudou enquanto você fazia a alteração. Abra-o de novo e repita.")
    {
    }
}
