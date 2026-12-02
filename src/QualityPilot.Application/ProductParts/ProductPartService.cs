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
        var part = new ProductPart(details.Name, details.Description, details.Manufacturer, details.Designation, details.ApplicationDate);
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

        part.Update(details.Name, details.Description, details.Manufacturer, details.Designation, details.ApplicationDate);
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

    private static void Validate(ProductPartDetails details)
    {
        if (string.IsNullOrWhiteSpace(details.Name) || details.Name.Length > 200 ||
            string.IsNullOrWhiteSpace(details.Description) || string.IsNullOrWhiteSpace(details.Manufacturer) ||
            string.IsNullOrWhiteSpace(details.Designation))
        {
            throw new ArgumentException("Name (maximum 200 characters), description, manufacturer, and designation are required.");
        }
    }

    private static ProductPartDto ToDto(ProductPart part) => new(
        part.Id, part.Name, part.Description, part.Manufacturer, part.Designation, part.ApplicationDate);
}
