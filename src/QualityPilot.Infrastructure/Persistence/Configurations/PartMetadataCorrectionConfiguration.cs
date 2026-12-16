using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps correction audit records independently of live parts.</summary>
public sealed class PartMetadataCorrectionConfiguration : IEntityTypeConfiguration<PartMetadataCorrection>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PartMetadataCorrection> builder)
    {
        builder.ToTable("PartMetadataCorrections", table =>
            table.HasCheckConstraint("CK_PartMetadataCorrections_PartId", "[PartId] > 0"));
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.AuditOrder).UseIdentityColumn();
        builder.Property(item => item.UserId).HasMaxLength(200).IsRequired();
        builder.Property(item => item.IdentityProvider).HasMaxLength(100).IsRequired();
        builder.Property(item => item.UserDetails).HasMaxLength(200).IsRequired();
        builder.Property(item => item.Reason).HasMaxLength(2000).IsRequired();
        builder.Property(item => item.RequestFingerprint).HasMaxLength(67).IsRequired();
        builder.Property(item => item.BeforeToken).HasMaxLength(67).IsRequired();
        builder.Property(item => item.AfterToken).HasMaxLength(67).IsRequired();
        builder.Property(item => item.BeforeJson).IsRequired();
        builder.Property(item => item.AfterJson).IsRequired();
        builder.Property(item => item.ProductIdsJson).IsRequired();
        builder.HasIndex(item => new { item.PartId, item.OccurredAt });
        builder.HasIndex(item => new { item.PartId, item.SubmissionId, item.AuditOrder });
    }
}
