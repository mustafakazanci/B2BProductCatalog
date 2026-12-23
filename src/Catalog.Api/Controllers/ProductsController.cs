using Catalog.Api.Data;
using Catalog.Api.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Controllers;

[ApiController]
[Route("products")]
public class ProductsController(CatalogDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ProductListResponse> List([FromQuery] ProductQuery query, CancellationToken ct)
    {
        // Yalnızca verilen filtreler SQL'e eklenir; böylece her sorgu kendine uygun index'i kullanabilir.
        var products = db.Products.AsNoTracking();
        if (query.Category is not null) products = products.Where(p => p.Category == query.Category);
        if (query.Brand is not null) products = products.Where(p => p.Brand == query.Brand);
        if (query.MinPrice is not null) products = products.Where(p => p.PriceTry >= query.MinPrice);
        if (query.MaxPrice is not null) products = products.Where(p => p.PriceTry <= query.MaxPrice);

        var totalCount = await products.CountAsync(ct);

        // Code benzersiz olduğu için sıra kesindir: ürünler sayfalar arasında tekrar etmez veya kaybolmaz.
        var sorted = query.Sort switch
        {
            "price_asc" => products.OrderBy(p => p.PriceTry).ThenBy(p => p.Code),
            "price_desc" => products.OrderByDescending(p => p.PriceTry).ThenBy(p => p.Code),
            _ => products.OrderBy(p => p.Code)
        };

        var items = await sorted
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(p => new ProductListItem(p.Code, p.Name, p.Category, p.Brand, p.PriceTry))
            .ToListAsync(ct);

        return new ProductListResponse(items, totalCount);
    }
}
