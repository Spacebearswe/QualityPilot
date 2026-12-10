using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QualityPilot.Domain.Interfaces;
using QualityPilot.Infrastructure.Persistence;
using QualityPilot.Infrastructure.Repositories;

namespace QualityPilot.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("DefaultConnection"),
                // Serverless Azure SQL rejects connections while resuming from auto-pause.
                sql => sql.EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(15), errorNumbersToAdd: null)));
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IProductPartRepository, ProductPartRepository>();
        services.AddScoped<IUseApprovalRepository, UseApprovalRepository>();
        services.AddScoped<IApprovalTypeRepository, ApprovalTypeRepository>();
        return services;
    }
}
