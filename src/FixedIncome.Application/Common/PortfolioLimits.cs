namespace FixedIncome.Application.Common;

// RN-22: o valor vem de Portfolio:MaxPositions, lido na partida.
public sealed record PortfolioLimits(int MaxPositions);
