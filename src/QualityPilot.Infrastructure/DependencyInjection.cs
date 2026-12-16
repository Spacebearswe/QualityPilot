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
        services.AddSingleton(new LegacyPartMetadataProtection(RequireWorkflowProtection(configuration, "ProtectLegacyPartMetadata")));
        services.AddScoped<LegacyPartMetadataService>();
        services.AddSingleton(new LegacyPartDeletionProtection(RequireWorkflowProtection(configuration, "ProtectLegacyPartDeletion")));
        services.AddScoped<LegacyPartDeletionService>();
        services.AddSingleton(new LegacyProductDeletionProtection(RequireWorkflowProtection(configuration, "ProtectLegacyProductDeletion")));
        services.AddScoped<LegacyProductDeletionService>();
        services.AddSingleton(new LegacyPartProductLinkProtection(RequireWorkflowProtection(configuration, "ProtectLegacyPartProductLinks")));
        services.AddScoped<LegacyPartProductLinkService>();
        services.AddSingleton(new LegacyAttachmentProtection(RequireWorkflowProtection(configuration, "ProtectLegacyAttachments")));
        services.AddScoped<LegacyAttachmentProtectionService>();
        services.AddSingleton(new AuditedCorrectionVerification(configuration["Workflow:RecognizeAuditedPartCorrections"]));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<PartSubmissionService>();
        services.AddScoped<CurrentPartSubmissionLookup>();
        services.AddScoped<PartContentTokenLookup>();
        services.AddScoped<WorkflowAuditLookup>();
        services.AddScoped<PartMetadataCorrectionAuditLookup>();
        services.AddScoped<PartCorrectionPreparationLookup>();
        services.AddScoped<PartUploadReservationLookup>();
        services.AddSingleton(new UploadReservationCoordination(configuration["Workflow:SinglePendingUploadReservation"]));
        services.AddScoped<PartUploadReservationService>();
        services.AddScoped<PartCreationRequestService>();
        services.AddScoped<PartReservedUploadService>();
        services.AddScoped<ApprovalDecisionService>();
        services.AddScoped<PartDraftService>();
        services.AddScoped<PartDraftSubmissionService>();
        services.AddScoped<LockedPartChangeService>();
        services.AddScoped<PartChangeRequestService>();
        services.AddScoped<PartUsabilityService>();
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

    private static string RequireWorkflowProtection(IConfiguration configuration, string name)
    {
        var setting = configuration[$"Workflow:{name}"];
        if (setting is not null && (!bool.TryParse(setting, out var enabled) || !enabled))
        {
            throw new InvalidOperationException($"Workflow:{name} must be true; disabling submitted-part protection is not supported.");
        }
        return "true";
    }
}
