using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps retained part-copy audit outcomes independently of live parts.</summary>
public sealed class PartCorrectionCopyOperationConfiguration : IEntityTypeConfiguration<PartCorrectionCopyOperation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PartCorrectionCopyOperation> builder)
    {
        builder.ToTable("PartCorrectionCopyOperations", table =>
            table.HasCheckConstraint("CK_PartCorrectionCopyOperations_Ids", "[SourcePartId] > 0 AND [ProductId] > 0 AND [CopyPartId] > 0"));
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.AuditOrder).ValueGeneratedOnAdd();
        builder.Property(item => item.UserId).HasMaxLength(200).IsRequired();
        builder.Property(item => item.IdentityProvider).HasMaxLength(100).IsRequired();
        builder.Property(item => item.UserDetails).HasMaxLength(200).IsRequired();
        builder.Property(item => item.Reason).HasMaxLength(2000).IsRequired();
        builder.Property(item => item.RequestFingerprint).HasMaxLength(67).IsRequired();
        builder.Property(item => item.SourceContentToken).HasMaxLength(67).IsRequired();
        builder.Property(item => item.CopyContentToken).HasMaxLength(67).IsRequired();
        builder.Property(item => item.BeforeJson).IsRequired();
        builder.Property(item => item.AfterJson).IsRequired();
        builder.Property(item => item.SourceProductIdsJson).IsRequired();
        builder.HasIndex(item => new { item.SourcePartId, item.OccurredAt });
        builder.HasIndex(item => new { item.SourcePartId, item.AuditOrder });
        builder.HasIndex(item => new { item.ProductId, item.OccurredAt });
    }
}
