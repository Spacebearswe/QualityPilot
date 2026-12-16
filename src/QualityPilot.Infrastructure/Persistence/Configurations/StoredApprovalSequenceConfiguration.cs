using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps stored sequences without cascading deletion of historical submissions.</summary>
public sealed class StoredApprovalSequenceConfiguration : IEntityTypeConfiguration<StoredApprovalSequence>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StoredApprovalSequence> builder)
    {
        builder.ToTable("ApprovalSequences");
        builder.HasKey(sequence => sequence.Id);
        builder.HasAlternateKey(sequence => new { sequence.Id, sequence.PartId });
        builder.Property(sequence => sequence.Id).ValueGeneratedNever();
        builder.HasIndex(sequence => sequence.PartId).IsUnique().HasFilter("[IsCurrent] = 1");
        builder.Property(sequence => sequence.StateJson).IsRequired();
        builder.Property(sequence => sequence.RowVersion).IsRowVersion();
    }
}
