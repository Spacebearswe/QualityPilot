using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

public class ProductPartConfiguration : IEntityTypeConfiguration<ProductPart>
{
    public void Configure(EntityTypeBuilder<ProductPart> builder)
    {
        builder.ToTable("ProductParts");
        builder.HasKey(productPart => productPart.Id);
        builder.Property(productPart => productPart.Name).IsRequired().HasMaxLength(200);
        builder.Property(productPart => productPart.Description).IsRequired();
        builder.Property(productPart => productPart.Manufacturer).IsRequired();
        builder.Property(productPart => productPart.Designation).IsRequired();
    }
}
