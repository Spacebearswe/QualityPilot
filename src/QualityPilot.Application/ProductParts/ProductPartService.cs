using QualityPilot.Application.Products;
using QualityPilot.Domain.Entities;
using QualityPilot.Domain.Interfaces;

namespace QualityPilot.Application.ProductParts;

/// <summary>Manages product parts and their relationships to products.</summary>
public class ProductPartService(IProductPartRepository repository, IProductRepository productRepository)
{
    /// <summary>Returns all product parts.</summary>
    public async Task<List<ProductPartDto>> GetAllAsync(CancellationToken cancellationToken) =>
        (await repository.GetAllAsync(cancellationToken)).Select(ToDto).ToList();

    /// <summary>Returns a product part, or null when it does not exist.</summary>
    public async Task<ProductPartDto?> GetAsync(int id, CancellationToken cancellationToken)
    {
        var part = await repository.GetByIdAsync(id, cancellationToken);
        return part is null ? null : ToDto(part);
    }

    /// <summary>Creates a product part.</summary>
    public async Task<ProductPartDto> CreateAsync(ProductPartDetails details, CancellationToken cancellationToken)
    {
        Validate(details);
        var part = NewPart(details);
        await repository.AddAsync(part, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return ToDto(part);
    }

    /// <summary>Returns the parts of a product, or null when the product does not exist.</summary>
    public async Task<List<ProductPartDto>?> GetForProductAsync(int productId, CancellationToken cancellationToken)
    {
        if (await productRepository.GetByIdAsync(productId, cancellationToken) is null)
        {
            return null;
        }

        return (await repository.GetByProductIdAsync(productId, cancellationToken)).Select(ToDto).ToList();
    }

    /// <summary>Creates a part linked to a product, or returns null when the product does not exist.</summary>
    public async Task<ProductPartDto?> CreateForProductAsync(int productId, ProductPartDetails details, CancellationToken cancellationToken)
    {
        Validate(details);
        var product = await productRepository.GetByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return null;
        }

        var part = NewPart(details);
        part.Products.Add(product);
        await repository.AddAsync(part, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return ToDto(part);
    }

    /// <summary>Updates a product part; returns false when it does not exist.</summary>
    public async Task<bool> UpdateAsync(int id, ProductPartDetails details, CancellationToken cancellationToken)
    {
        Validate(details);
        var part = await repository.GetByIdAsync(id, cancellationToken);
        if (part is null)
        {
            return false;
        }

        ApplyMetadata(part, details);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Deletes a product part; returns false when it does not exist.</summary>
    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var part = await repository.GetByIdAsync(id, cancellationToken);
        if (part is null)
        {
            return false;
        }

        repository.Remove(part);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Returns the products using a part, or null if the part does not exist.</summary>
    public async Task<List<ProductDto>?> GetProductsAsync(int id, CancellationToken cancellationToken)
    {
        var part = await repository.GetByIdWithProductsAsync(id, cancellationToken);
        return part?.Products.Select(product => new ProductDto(
            product.Id, product.Name, product.Description, product.Manufacturer, product.Designation, product.ApplicationDate)).ToList();
    }

    /// <summary>Links a product and a part, returning false if either does not exist.</summary>
    public async Task<bool> LinkProductAsync(int partId, int productId, CancellationToken cancellationToken)
    {
        var part = await repository.GetByIdWithProductsAsync(partId, cancellationToken);
        if (part is null)
        {
            return false;
        }

        var product = await productRepository.GetByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return false;
        }

        if (!part.Products.Any(linked => linked.Id == productId))
        {
            part.Products.Add(product);
            await repository.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    /// <summary>Unlinks a product and a part, returning false if either does not exist.</summary>
    public async Task<bool> UnlinkProductAsync(int partId, int productId, CancellationToken cancellationToken)
    {
        var part = await repository.GetByIdWithProductsAsync(partId, cancellationToken);
        if (part is null)
        {
            return false;
        }

        var product = await productRepository.GetByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return false;
        }

        var linked = part.Products.FirstOrDefault(item => item.Id == productId);
        if (linked is not null)
        {
            part.Products.Remove(linked);
            await repository.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    /// <summary>Validates part metadata before creating or changing a part.</summary>
    /// <param name="details">The proposed part metadata.</param>
    public static void Validate(ProductPartDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (string.IsNullOrWhiteSpace(details.Name) || details.Name.Length > 200)
        {
            throw new ArgumentException("Name is required and can be at most 200 characters.");
        }
    }

    /// <summary>Applies validated metadata using the same normalization as legacy updates.</summary>
    /// <param name="part">The part to change.</param>
    /// <param name="details">The proposed part metadata.</param>
    public static void ApplyMetadata(ProductPart part, ProductPartDetails details)
    {
        ArgumentNullException.ThrowIfNull(part);
        Validate(details);
        part.Update(details.Name, Normalize(details.Description), Normalize(details.Manufacturer), Normalize(details.Designation), details.ApplicationDate);
    }

    private static string Normalize(string? value) => value?.Trim() ?? string.Empty;

    private static ProductPart NewPart(ProductPartDetails details) => new(
        details.Name, Normalize(details.Description), Normalize(details.Manufacturer), Normalize(details.Designation), details.ApplicationDate);

    private static ProductPartDto ToDto(ProductPart part) => new(
        part.Id, part.Name, part.Description, part.Manufacturer, part.Designation, part.ApplicationDate);
}
