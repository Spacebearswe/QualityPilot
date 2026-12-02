using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

public class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.ToTable("Documents");
        builder.HasKey(document => document.Id);
        builder.Property(document => document.Name).IsRequired().HasMaxLength(200);
        builder.Property(document => document.Notes).IsRequired().HasMaxLength(2000);
        builder.HasOne<Product>().WithMany().HasForeignKey(document => document.ProductId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<ProductPart>().WithMany().HasForeignKey(document => document.PartId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(document => document.Blob).WithOne().HasForeignKey<DocumentBlob>(blob => blob.DocumentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class DocumentBlobConfiguration : IEntityTypeConfiguration<DocumentBlob>
{
    public void Configure(EntityTypeBuilder<DocumentBlob> builder)
    {
        builder.ToTable("DocumentBlobs");
        builder.HasKey(blob => blob.DocumentId);
        builder.Property(blob => blob.ContentType).IsRequired().HasMaxLength(200);
        builder.Property(blob => blob.OriginalBytes).IsRequired();
        builder.Property(blob => blob.ThumbnailBytes).IsRequired();
    }
}
