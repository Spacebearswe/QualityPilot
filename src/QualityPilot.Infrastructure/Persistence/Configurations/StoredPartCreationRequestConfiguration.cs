using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps retained part creation results without cascading from live entities.</summary>
public sealed class StoredPartCreationRequestConfiguration : IEntityTypeConfiguration<StoredPartCreationRequest>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StoredPartCreationRequest> builder)
    {
        builder.ToTable("PartCreationRequests", table =>
            table.HasCheckConstraint("CK_PartCreationRequests_ProductId", "[ProductId] > 0"));
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.UserId).HasMaxLength(200).IsRequired();
        builder.Property(item => item.IdentityProvider).HasMaxLength(100).IsRequired();
        builder.Property(item => item.Fingerprint).HasMaxLength(67).IsRequired();
    }
}
