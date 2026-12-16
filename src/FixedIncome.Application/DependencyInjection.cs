using FixedIncome.Application.Services;
using FixedIncome.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FixedIncome.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Relógio injetado para a data atual nunca vir de DateTime.UtcNow, com fuso de Brasília
        // (R-01); TryAdd deixa os testes trocarem.
        services.TryAddSingleton<TimeProvider, BrasiliaTimeProvider>();

        services.AddScoped<MarketDataLoader>();
        services.AddScoped<PositionProjector>();

        services.AddScoped<ICreateAssetUseCase, CreateAssetUseCase>();
        services.AddScoped<IGetAllAssetsUseCase, GetAllAssetsUseCase>();
        services.AddScoped<IGetAssetByIdUseCase, GetAssetByIdUseCase>();
        services.AddScoped<IUpdateAssetUseCase, UpdateAssetUseCase>();
        services.AddScoped<IDeleteAssetUseCase, DeleteAssetUseCase>();
        services.AddScoped<ICreatePositionUseCase, CreatePositionUseCase>();
        services.AddScoped<IGetAllPositionsUseCase, GetAllPositionsUseCase>();
        services.AddScoped<IGetPositionProjectionUseCase, GetPositionProjectionUseCase>();
        services.AddScoped<IGetPortfolioSummaryUseCase, GetPortfolioSummaryUseCase>();
        services.AddScoped<IGetAssetProjectionUseCase, GetAssetProjectionUseCase>();
        services.AddScoped<IImportIndexRatesUseCase, ImportIndexRatesUseCase>();
        services.AddScoped<IGetIndexRatesUseCase, GetIndexRatesUseCase>();
        services.AddScoped<IGetIndexAccumulationUseCase, GetIndexAccumulationUseCase>();
        services.AddScoped<IGetIndexMonthlyVariationUseCase, GetIndexMonthlyVariationUseCase>();

        return services;
    }
}
