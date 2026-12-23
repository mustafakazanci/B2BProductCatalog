using System.ComponentModel.DataAnnotations;

namespace Catalog.Api.DTOs;

// Alt sınır, decimal(18,6) sütununa sıfır olarak yuvarlanmayan en küçük değerdir.
public record UpdateRateRequest([Range(0.000001, 1_000_000)] decimal Rate);
public record RateResponse(string Currency, decimal Rate);
