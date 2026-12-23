namespace Catalog.Api.Entity;

public class Product
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public required string Brand { get; set; }

    /// <summary>En ucuz varyantın TRY karşılığı. Kur veya varyant değişince yeniden hesaplanır.</summary>
    public decimal PriceTry { get; set; }
}
