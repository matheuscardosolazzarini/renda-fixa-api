namespace FixedIncome.Domain.ValueObjects;

// Um mês da variação mensal (RN-20). From e EffectiveTo são o início e o fim passados à RN-13 para
// o item: no CDI o fim é exclusivo (outubro termina em 11-01); no IPCA é inclusivo. IsPartial diz se
// a variação do item não é a do mês inteiro: no CDI, algum dia útil do mês fica fora do item; no
// IPCA é sempre falso, porque o item é o mês de competência cheio.
public readonly record struct IndexMonthlyItem(
    DateOnly Month, DateOnly From, DateOnly EffectiveTo, decimal VariationPercentage, bool IsPartial);

// EffectiveTo é o da RN-13 para o período pedido, e nulo quando nenhum período foi coberto (lista
// vazia, D-5). Com a lista não vazia, pode ser posterior ao fim do último item quando o último
// pedaço do CDI não tem dia útil e é omitido.
public sealed record IndexMonthlyVariation(IReadOnlyList<IndexMonthlyItem> Months, DateOnly? EffectiveTo);
