using FixedIncome.Domain.Enums;

namespace FixedIncome.Application.DTOs;

// EffectiveTo é o da RN-13 para o período pedido, e nulo quando nenhum período foi coberto
// (Months vazio, RN-20 D-5). Só aqui o campo é anulável: devolver o corte daria EffectiveTo < From.
public record IndexMonthlyVariationResponse(
    IndexType IndexType,
    DateOnly From,
    DateOnly To,
    DateOnly? EffectiveTo,
    IReadOnlyList<IndexMonthlyItemResponse> Months);
