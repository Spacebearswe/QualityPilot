using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

/// <summary>Maps history without cascading dependencies so records survive deletion.</summary>
public sealed class ApprovalHistoryConfiguration : IEntityTypeConfiguration<ApprovalHistory>
{
    public void Configure(EntityTypeBuilder<ApprovalHistory> builder)
    {
        builder.ToTable("ApprovalHistory");
        builder.HasKey(history => history.Id);
        builder.HasIndex(history => new { history.PartId, history.OccurredAt });
        builder.Property(history => history.EventType).IsRequired().HasMaxLength(30);
        builder.Property(history => history.PreviousStatus).HasMaxLength(50);
        builder.Property(history => history.NewStatus).IsRequired().HasMaxLength(50);
        builder.Property(history => history.UserId).IsRequired().HasMaxLength(200);
        builder.Property(history => history.IdentityProvider).IsRequired().HasMaxLength(100);
        builder.Property(history => history.UserDetails).IsRequired().HasMaxLength(200);
        builder.Property(history => history.Reason).HasMaxLength(2000);
    }
}
