using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps retained change requests and their review decisions.</summary>
public sealed class PartChangeRequestConfiguration : IEntityTypeConfiguration<PartChangeRequest>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PartChangeRequest> builder)
    {
        builder.ToTable("PartChangeRequests");
        builder.HasKey(request => request.Id);
        builder.Property(request => request.Message).IsRequired().HasMaxLength(2000);
        builder.Property(request => request.Status).IsRequired().HasMaxLength(20);
        builder.Property(request => request.RequestedById).IsRequired().HasMaxLength(200);
        builder.Property(request => request.RequestedByProvider).IsRequired().HasMaxLength(100);
        builder.Property(request => request.RequestedByName).IsRequired().HasMaxLength(200);
        builder.Property(request => request.ReviewedById).HasMaxLength(200);
        builder.Property(request => request.ReviewedByProvider).HasMaxLength(100);
        builder.Property(request => request.ReviewedByName).HasMaxLength(200);
        builder.Property(request => request.Response).HasMaxLength(2000);
        builder.HasOne<ProductPart>().WithMany().HasForeignKey(request => request.PartId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PartSubmissionAudit>().WithMany().HasForeignKey(request => request.AppliedSubmissionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(request => request.AppliedSubmissionId).IsUnique().HasFilter("[AppliedSubmissionId] IS NOT NULL");
    }
}
