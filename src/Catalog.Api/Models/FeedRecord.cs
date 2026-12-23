namespace Catalog.Api.Models;

public record FeedVariant(string Sku, decimal Price, string Currency, int Stock);

public record FeedProduct(
    string Code, string Name, string Category, string Brand, string Description, List<FeedVariant> Variants);

/// <summary>Dosyadaki bir ürün kaydı: ya geçerli bir ürün ya da ret nedeni taşır.</summary>
public record FeedRecord(int Number, string? Code, FeedProduct? Product, string? Error);
