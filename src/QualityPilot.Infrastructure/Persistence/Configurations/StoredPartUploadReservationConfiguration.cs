using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps upload reservations and retained cancellation tombstones.</summary>
public sealed class StoredPartUploadReservationConfiguration : IEntityTypeConfiguration<StoredPartUploadReservation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StoredPartUploadReservation> builder)
    {
        builder.ToTable("PartUploadReservations", table =>
        {
            table.HasCheckConstraint("CK_PartUploadReservations_Kind", "[Kind] IN ('Document', 'Picture')");
            table.HasCheckConstraint("CK_PartUploadReservations_Completion", "([AttachmentId] IS NULL AND [ContentFingerprint] IS NULL) OR ([AttachmentId] IS NOT NULL AND [AttachmentId] > 0 AND [ContentFingerprint] IS NOT NULL AND [IsCancelled] = 0)");
        });
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.Kind).HasMaxLength(20).IsRequired();
        builder.Property(item => item.ContentFingerprint).HasMaxLength(67);
        builder.Property(item => item.UserId).HasMaxLength(200).IsRequired();
        builder.Property(item => item.IdentityProvider).HasMaxLength(100).IsRequired();
        builder.HasIndex(item => new { item.PartId, item.IsCancelled });
    }
}
