using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps independent file additions to a part draft.</summary>
public sealed class StoredDraftAttachmentConfiguration : IEntityTypeConfiguration<StoredDraftAttachment>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StoredDraftAttachment> builder)
    {
        builder.ToTable("PartDraftAttachments");
        builder.HasKey(attachment => new { attachment.PartId, attachment.Id });
        builder.Property(attachment => attachment.Kind).HasMaxLength(20).IsRequired();
        builder.Property(attachment => attachment.Name).HasMaxLength(200).IsRequired();
        builder.Property(attachment => attachment.Notes).HasMaxLength(2000).IsRequired();
        builder.Property(attachment => attachment.ContentType).HasMaxLength(200).IsRequired();
        builder.Property<byte[]>("originalBytes").HasColumnName("OriginalBytes").IsRequired();
        builder.Property<byte[]>("thumbnailBytes").HasColumnName("ThumbnailBytes").IsRequired();
        builder.HasOne<StoredPartDraft>().WithMany().HasForeignKey(attachment => attachment.PartId).OnDelete(DeleteBehavior.Restrict);
    }
}
