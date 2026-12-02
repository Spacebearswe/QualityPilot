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
            options.UseSqlServer(configuration.GetConnectionString("DefaultConnection")));
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IProductPartRepository, ProductPartRepository>();
        services.AddScoped<IUseApprovalRepository, UseApprovalRepository>();
        services.AddScoped<IApprovalTypeRepository, ApprovalTypeRepository>();
        return services;
    }
}
