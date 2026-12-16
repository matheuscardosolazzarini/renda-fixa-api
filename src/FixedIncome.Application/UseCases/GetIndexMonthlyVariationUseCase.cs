using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.Services;
using FixedIncome.Domain.Common;
using FixedIncome.Domain.Enums;
using FixedIncome.Domain.ValueObjects;

namespace FixedIncome.Application.UseCases;

public interface IGetIndexMonthlyVariationUseCase
{
    Task<ApiResponse<IndexMonthlyVariationResponse>> ExecuteAsync(IndexType indexType, DateOnly from, DateOnly to);
}

public class GetIndexMonthlyVariationUseCase : IGetIndexMonthlyVariationUseCase
{
    private readonly MarketDataLoader _marketDataLoader;

    public GetIndexMonthlyVariationUseCase(MarketDataLoader marketDataLoader)
    {
        _marketDataLoader = marketDataLoader;
    }

    public async Task<ApiResponse<IndexMonthlyVariationResponse>> ExecuteAsync(
        IndexType indexType, DateOnly from, DateOnly to)
    {
        // Só CDI e IPCA têm cotação; o pré-fixado não tem série.
        if (indexType is not (IndexType.Cdi or IndexType.Ipca))
        {
            return ApiResponse<IndexMonthlyVariationResponse>.BadRequest("Só há cotação para CDI e IPCA.");
        }

        try
        {
            // As regras do período (ordem, período vazio do CDI e limite de meses) são do domínio;
            // chamá-las antes do LoadAsync recusa sem carregar o mercado.
            IndexAccumulation.EnsureMonthlyPeriod(indexType, from, to);

            var market = await _marketDataLoader.LoadAsync(from, to);

            var result = indexType == IndexType.Cdi
                ? IndexAccumulation.CdiMonthly(market, from, to)
                : IndexAccumulation.IpcaMonthly(market, from, to);

            var months = result.Months
                .Select(item => new IndexMonthlyItemResponse(
                    item.Month, item.From, item.EffectiveTo, item.VariationPercentage, item.IsPartial))
                .ToList();

            return ApiResponse<IndexMonthlyVariationResponse>.Ok(
                new IndexMonthlyVariationResponse(indexType, from, to, result.EffectiveTo, months));
        }
        catch (DomainException ex)
        {
            return ApiResponse<IndexMonthlyVariationResponse>.BadRequest(ex.Message);
        }
    }
}
