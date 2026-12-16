namespace FixedIncome.Application.DTOs;

// Month é o dia 1 do mês de competência; From e EffectiveTo são o início e o fim usados na RN-13
// para o item, e IsPartial diz se a variação não cobre o mês inteiro (RN-20 D-4).
public record IndexMonthlyItemResponse(
    DateOnly Month,
    DateOnly From,
    DateOnly EffectiveTo,
    decimal VariationPercentage,
    bool IsPartial);
