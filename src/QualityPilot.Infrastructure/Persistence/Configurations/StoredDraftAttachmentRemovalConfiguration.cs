using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps draft exclusions to both their draft and original snapshot attachment.</summary>
public sealed class StoredDraftAttachmentRemovalConfiguration : IEntityTypeConfiguration<StoredDraftAttachmentRemoval>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StoredDraftAttachmentRemoval> builder)
    {
        builder.ToTable("PartDraftAttachmentRemovals");
        builder.HasKey(item => new { item.PartId, item.Kind, item.SourceId });
        builder.Property(item => item.Kind).HasMaxLength(20).IsRequired();
        builder.HasOne<StoredPartDraft>().WithMany()
            .HasForeignKey(item => new { item.SubmissionId, item.PartId })
            .HasPrincipalKey(draft => new { draft.SubmissionId, draft.PartId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredSnapshotAttachment>().WithMany()
            .HasForeignKey(item => new { item.SubmissionId, item.Kind, item.SourceId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
