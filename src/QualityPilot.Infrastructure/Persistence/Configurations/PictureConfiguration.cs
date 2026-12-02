using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence.Configurations;

public class PictureConfiguration : IEntityTypeConfiguration<Picture>
{
    public void Configure(EntityTypeBuilder<Picture> builder)
    {
        builder.ToTable("Pictures");
        builder.HasKey(picture => picture.Id);
        builder.Property(picture => picture.Name).IsRequired().HasMaxLength(200);
        builder.Property(picture => picture.Notes).IsRequired().HasMaxLength(2000);
        builder.HasOne<Product>().WithMany().HasForeignKey(picture => picture.ProductId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<ProductPart>().WithMany().HasForeignKey(picture => picture.PartId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(picture => picture.Blob).WithOne().HasForeignKey<PictureBlob>(blob => blob.PictureId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class PictureBlobConfiguration : IEntityTypeConfiguration<PictureBlob>
{
    public void Configure(EntityTypeBuilder<PictureBlob> builder)
    {
        builder.ToTable("PictureBlobs");
        builder.HasKey(blob => blob.PictureId);
        builder.Property(blob => blob.ContentType).IsRequired().HasMaxLength(200);
        builder.Property(blob => blob.OriginalBytes).IsRequired();
        builder.Property(blob => blob.ThumbnailBytes).IsRequired();
    }
}
