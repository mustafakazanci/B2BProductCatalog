using Catalog.Api.DTOs;
using Catalog.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Catalog.Api.Controllers;

[ApiController]
[Route("rates")]
public class RatesController(RateService rates) : ControllerBase
{
    [HttpPut("{currency}")]
    public async Task<IActionResult> Update(string currency, UpdateRateRequest request, CancellationToken ct)
    {
        // SQL Server "try" ile "TRY" değerini eşit sayar; kontrol de aynı şekilde davranmalı.
        currency = currency.Trim().ToUpperInvariant();

        if (currency == "TRY")
            return Problem("TRY temel para birimidir, kuru değiştirilemez.", statusCode: StatusCodes.Status400BadRequest);
        if (!await rates.UpdateAsync(currency, request.Rate, ct))
            return Problem("Para birimi bulunamadı.", statusCode: StatusCodes.Status404NotFound);

        return Ok(new RateResponse(currency, request.Rate));
    }
}
