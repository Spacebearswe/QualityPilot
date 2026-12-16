using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps retained cancellation fences without cascading from live parts.</summary>
public sealed class PartCorrectionCancellationConfiguration : IEntityTypeConfiguration<PartCorrectionCancellation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PartCorrectionCancellation> builder)
    {
        builder.ToTable("PartCorrectionCancellations", table =>
            table.HasCheckConstraint("CK_PartCorrectionCancellations_PartId", "[PartId] > 0"));
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.RequestFingerprint).HasMaxLength(67).IsRequired();
    }
}
