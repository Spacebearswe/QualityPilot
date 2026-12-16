using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps retained snapshots and copied attachment content.</summary>
public sealed class StoredPartSnapshotConfiguration : IEntityTypeConfiguration<StoredPartSnapshot>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StoredPartSnapshot> builder)
    {
        builder.ToTable("PartSubmissionSnapshots");
        builder.HasKey(snapshot => snapshot.Id);
        builder.Property(snapshot => snapshot.Id).ValueGeneratedNever();
        builder.Property(snapshot => snapshot.Name).HasMaxLength(200).IsRequired();
        builder.Property(snapshot => snapshot.Description).IsRequired();
        builder.Property(snapshot => snapshot.Manufacturer).IsRequired();
        builder.Property(snapshot => snapshot.Designation).IsRequired();
        builder.HasOne<StoredApprovalSequence>().WithOne()
            .HasForeignKey<StoredPartSnapshot>(snapshot => new { snapshot.Id, snapshot.PartId })
            .HasPrincipalKey<StoredApprovalSequence>(sequence => new { sequence.Id, sequence.PartId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(snapshot => snapshot.Attachments).WithOne()
            .HasForeignKey(attachment => attachment.SnapshotId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(snapshot => snapshot.Attachments).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>Maps the snapshot's independent copies of attachment data.</summary>
public sealed class StoredSnapshotAttachmentConfiguration : IEntityTypeConfiguration<StoredSnapshotAttachment>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StoredSnapshotAttachment> builder)
    {
        builder.ToTable("PartSubmissionSnapshotAttachments");
        builder.HasKey(attachment => new { attachment.SnapshotId, attachment.Kind, attachment.SourceId });
        builder.Property(attachment => attachment.Kind).HasMaxLength(20);
        builder.Property(attachment => attachment.Name).HasMaxLength(200).IsRequired();
        builder.Property(attachment => attachment.Notes).HasMaxLength(2000).IsRequired();
        builder.Property(attachment => attachment.ContentType).HasMaxLength(200).IsRequired();
        builder.Property<byte[]>("originalBytes").HasColumnName("OriginalBytes").IsRequired();
        builder.Property<byte[]>("thumbnailBytes").HasColumnName("ThumbnailBytes").IsRequired();
    }
}
