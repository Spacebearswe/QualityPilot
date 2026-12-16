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
        builder.HasIndex(approval => approval.AuditId).IsUnique();
        builder.Property(approval => approval.AuditId).HasDefaultValueSql("NEWID()");
        builder.Property(approval => approval.RowVersion).IsRowVersion();
        builder.HasOne<ProductPart>().WithMany().HasForeignKey(approval => approval.PartId).OnDelete(DeleteBehavior.SetNull);
        builder.Property(approval => approval.Status).IsRequired().HasMaxLength(50).HasDefaultValue("Pending");
        builder.Property(approval => approval.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(approval => approval.ApprovedBy).IsRequired().HasMaxLength(200);
        builder.Property(approval => approval.Notes).IsRequired();
        builder.Property(approval => approval.DocumentReference).IsRequired().HasMaxLength(500);
        builder.HasOne<ApprovalType>()
            .WithMany()
            .HasForeignKey(approval => approval.ApprovalTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
