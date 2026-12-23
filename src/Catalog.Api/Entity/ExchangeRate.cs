namespace Catalog.Api.Entity;

public class ExchangeRate
{
    public required string Currency { get; set; }
    public decimal Rate { get; set; }
}
