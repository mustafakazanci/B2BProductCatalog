namespace Catalog.Api.Entity;

/// <summary>Uzun metin, listeleme sorgularına yük olmaması için ayrı tabloda tutulur.</summary>
public class ProductDescription
{
    public required string ProductCode { get; set; }
    public required string Description { get; set; }
}
