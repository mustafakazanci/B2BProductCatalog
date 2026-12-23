using Catalog.Api.Data;
using Catalog.Api.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Controllers;

[ApiController]
[Route("variants")]
public class VariantsController(CatalogDbContext db) : ControllerBase
{
    [HttpGet("{sku}/stock")]
    public async Task<ActionResult<StockResponse>> GetStock(string sku, CancellationToken ct)
    {
        var stock = await db.Variants.Where(v => v.Sku == sku)
            .Select(v => new StockResponse(v.OnHand, v.Reserved, v.OnHand - v.Reserved))
            .FirstOrDefaultAsync(ct);
        return stock is null ? NotFound() : stock;
    }
}
