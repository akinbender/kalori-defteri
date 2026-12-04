using Kalori.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Kalori.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddKaloriCore(this IServiceCollection services)
    {
        services.AddSingleton(NutritionConfig.Load());
        services.AddScoped<AppState>();
        services.AddScoped<IEstimator, Estimator>();
        return services;
    }
}
