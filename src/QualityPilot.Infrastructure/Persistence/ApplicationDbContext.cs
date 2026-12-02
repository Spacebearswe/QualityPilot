using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductPart> ProductParts => Set<ProductPart>();
    public DbSet<ApprovalType> ApprovalTypes => Set<ApprovalType>();
    public DbSet<UseApproval> UseApprovals => Set<UseApproval>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentBlob> DocumentBlobs => Set<DocumentBlob>();
    public DbSet<Picture> Pictures => Set<Picture>();
    public DbSet<PictureBlob> PictureBlobs => Set<PictureBlob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
}
