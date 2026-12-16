using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps retained sequence decision transitions.</summary>
public sealed class ApprovalDecisionAuditConfiguration : IEntityTypeConfiguration<ApprovalDecisionAudit>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ApprovalDecisionAudit> builder)
    {
        builder.ToTable("ApprovalDecisionAudits");
        builder.HasKey(audit => new { audit.OperationId, audit.StepKey });
        builder.Property(audit => audit.StepKey).HasMaxLength(100);
        builder.Property(audit => audit.PreviousStatus).HasMaxLength(50).IsRequired();
        builder.Property(audit => audit.NewStatus).HasMaxLength(50).IsRequired();
        builder.Property(audit => audit.UserId).HasMaxLength(200).IsRequired();
        builder.Property(audit => audit.IdentityProvider).HasMaxLength(100).IsRequired();
        builder.Property(audit => audit.UserDetails).HasMaxLength(200).IsRequired();
        builder.Property(audit => audit.Reason).HasMaxLength(2000);
        builder.HasIndex(audit => new { audit.PartId, audit.OccurredAt });
        builder.HasOne<StoredApprovalSequence>().WithMany()
            .HasForeignKey(audit => new { audit.SubmissionId, audit.PartId })
            .HasPrincipalKey(sequence => new { sequence.Id, sequence.PartId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
