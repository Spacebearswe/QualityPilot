using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

public class UseApprovalConfiguration : IEntityTypeConfiguration<UseApproval>
{
    public void Configure(EntityTypeBuilder<UseApproval> builder)
    {
        builder.ToTable("UseApprovals");
        builder.HasKey(approval => approval.Id);
        builder.Property(approval => approval.ApprovedBy).IsRequired().HasMaxLength(200);
        builder.Property(approval => approval.Notes).IsRequired();
        builder.Property(approval => approval.DocumentReference).IsRequired().HasMaxLength(500);
        builder.HasOne<ApprovalType>()
            .WithMany()
            .HasForeignKey(approval => approval.ApprovalTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
