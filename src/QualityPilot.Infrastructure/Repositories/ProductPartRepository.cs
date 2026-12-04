using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;
using QualityPilot.Domain.Interfaces;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Infrastructure.Repositories;

/// <summary>Stores product parts using the application database.</summary>
public class ProductPartRepository(ApplicationDbContext db) : IProductPartRepository
{
    /// <inheritdoc />
    public Task<List<ProductPart>> GetAllAsync(CancellationToken cancellationToken) =>
        db.ProductParts.AsNoTracking().ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<ProductPart?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        db.ProductParts.FirstOrDefaultAsync(part => part.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<ProductPart?> GetByIdWithProductsAsync(int id, CancellationToken cancellationToken) =>
        db.ProductParts.Include(part => part.Products).FirstOrDefaultAsync(part => part.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<List<ProductPart>> GetByProductIdAsync(int productId, CancellationToken cancellationToken) =>
        db.ProductParts.AsNoTracking()
            .Where(part => part.Products.Any(product => product.Id == productId))
            .OrderBy(part => part.Id)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task AddAsync(ProductPart productPart, CancellationToken cancellationToken) =>
        await db.ProductParts.AddAsync(productPart, cancellationToken);

    /// <inheritdoc />
    public void Remove(ProductPart productPart) => db.ProductParts.Remove(productPart);

    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
