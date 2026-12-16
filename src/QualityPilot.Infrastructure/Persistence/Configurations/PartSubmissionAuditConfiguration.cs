using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps submission events without a cascading dependency on live parts.</summary>
public sealed class PartSubmissionAuditConfiguration : IEntityTypeConfiguration<PartSubmissionAudit>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PartSubmissionAudit> builder)
    {
        builder.ToTable("PartSubmissionAudits");
        builder.HasKey(audit => audit.SubmissionId);
        builder.Property(audit => audit.SubmissionId).ValueGeneratedNever();
        builder.Property(audit => audit.UserId).HasMaxLength(200).IsRequired();
        builder.Property(audit => audit.IdentityProvider).HasMaxLength(100).IsRequired();
        builder.Property(audit => audit.UserDetails).HasMaxLength(200).IsRequired();
        builder.Property(audit => audit.Reason).HasMaxLength(2000);
        builder.HasIndex(audit => new { audit.PartId, audit.OccurredAt });
        builder.HasOne<StoredApprovalSequence>().WithOne()
            .HasForeignKey<PartSubmissionAudit>(audit => new { audit.SubmissionId, audit.PartId })
            .HasPrincipalKey<StoredApprovalSequence>(sequence => new { sequence.Id, sequence.PartId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
