using System.ComponentModel.DataAnnotations;

namespace Catalog.Api.DTOs;

public class ProductQuery
{
    public string? Category { get; set; }
    public string? Brand { get; set; }

    [Range(0, 1e15)]
    public decimal? MinPrice { get; set; }

    [Range(0, 1e15)]
    public decimal? MaxPrice { get; set; }

    [RegularExpression("price_asc|price_desc", ErrorMessage = "sort, price_asc veya price_desc olabilir.")]
    public string? Sort { get; set; }

    // Üst sınır, atlanacak satır sayısının int sınırını aşmasını önler.
    [Range(1, 10_000_000)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 20;
}

public record ProductListItem(string Code, string Name, string Category, string Brand, decimal Price);
public record ProductListResponse(List<ProductListItem> Items, int TotalCount);
