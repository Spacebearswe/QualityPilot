using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps the separate metadata draft and its concurrency token.</summary>
public sealed class StoredPartDraftConfiguration : IEntityTypeConfiguration<StoredPartDraft>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StoredPartDraft> builder)
    {
        builder.ToTable("PartDrafts");
        builder.HasKey(draft => draft.PartId);
        builder.Property(draft => draft.PartId).ValueGeneratedNever();
        builder.Property(draft => draft.Name).HasMaxLength(200).IsRequired();
        builder.Property(draft => draft.Description).IsRequired();
        builder.Property(draft => draft.Manufacturer).IsRequired();
        builder.Property(draft => draft.Designation).IsRequired();
        builder.Property(draft => draft.RowVersion).IsRowVersion();
        builder.HasOne<StoredApprovalSequence>().WithMany()
            .HasForeignKey(draft => new { draft.SubmissionId, draft.PartId })
            .HasPrincipalKey(sequence => new { sequence.Id, sequence.PartId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
