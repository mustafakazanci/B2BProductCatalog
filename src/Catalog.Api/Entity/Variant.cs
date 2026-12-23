namespace Catalog.Api.Entity;

public class Variant
{
    public required string Sku { get; set; }
    public required string ProductCode { get; set; }
    public decimal ListPrice { get; set; }
    public required string Currency { get; set; }
    public int OnHand { get; set; }
    public int Reserved { get; set; }
}
