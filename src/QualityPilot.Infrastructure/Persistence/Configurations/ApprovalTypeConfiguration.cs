using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

public class ApprovalTypeConfiguration : IEntityTypeConfiguration<ApprovalType>
{
    public void Configure(EntityTypeBuilder<ApprovalType> builder)
    {
        builder.ToTable("ApprovalTypes");
        builder.HasKey(approvalType => approvalType.Id);
        builder.Property(approvalType => approvalType.ApprovalName).IsRequired().HasMaxLength(200);
        builder.Property(approvalType => approvalType.Notes).IsRequired();
    }
}
