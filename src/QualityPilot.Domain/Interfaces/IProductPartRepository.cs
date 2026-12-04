using QualityPilot.Domain.Entities;

namespace QualityPilot.Domain.Interfaces;

/// <summary>Provides access to product parts and their product relationships.</summary>
public interface IProductPartRepository
{
    /// <summary>Returns all product parts.</summary>
    Task<List<ProductPart>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Returns a product part by its identifier.</summary>
    Task<ProductPart?> GetByIdAsync(int id, CancellationToken cancellationToken);

    /// <summary>Returns a product part with its linked products.</summary>
    Task<ProductPart?> GetByIdWithProductsAsync(int id, CancellationToken cancellationToken);

    /// <summary>Returns the parts linked to a product.</summary>
    Task<List<ProductPart>> GetByProductIdAsync(int productId, CancellationToken cancellationToken);

    /// <summary>Adds a product part.</summary>
    Task AddAsync(ProductPart productPart, CancellationToken cancellationToken);

    /// <summary>Removes a product part.</summary>
    void Remove(ProductPart productPart);

    /// <summary>Persists pending changes.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
