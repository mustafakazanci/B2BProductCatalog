using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Catalog.Api.Imports;

public record FeedVariant(string Sku, decimal Price, string Currency, int Stock);

public record FeedProduct(
    string Code, string Name, string Category, string Brand, string Description, List<FeedVariant> Variants);

/// <summary>Dosyadaki bir ürün kaydı: ya geçerli bir ürün ya da ret nedeni taşır.</summary>
public record FeedRecord(int Number, string? Code, FeedProduct? Product, string? Error);

public static class FeedReader
{
    // PriceTry decimal(18,2) sütununun, izin verilen en yüksek kurla bile taşmamasını sağlar.
    private const decimal MaxPrice = 1_000_000_000m;

    /// <summary>Dosyayı akış halinde okur: bellekte aynı anda tek bir ürün bulunur.</summary>
    public static IEnumerable<FeedRecord> Read(Stream stream, IReadOnlySet<string> currencies)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { IgnoreWhitespace = true });
        var number = 0;

        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Name == "product")
            {
                // ReadFrom okuyucuyu ürünün sonrasına ilerletir. Burada ayrıca Read()
                // çağırmak, hemen arkasından gelen ürünü atlardı.
                var element = (XElement)XNode.ReadFrom(reader);
                yield return Parse(++number, element, currencies);
            }
            else
            {
                reader.Read();
            }
        }
    }

    private static FeedRecord Parse(int number, XElement element, IReadOnlySet<string> currencies)
    {
        var code = element.Attribute("code")?.Value.Trim() ?? "";
        FeedRecord Reject(string reason) => new(number, code, null, reason);

        var name = Text(element, "name");
        var category = Text(element, "category");
        var brand = Text(element, "brand");

        if (!IsCode(code, 32)) return Reject("Ürün kodu boş veya geçersiz");
        if (name.Length == 0) return Reject("Ürün adı boş");
        if (name.Length > 200) return Reject("Ürün adı 200 karakterden uzun");
        if (category.Length > 0 && !IsCode(category, 32)) return Reject("Kategori geçersiz");
        if (brand.Length > 0 && !IsCode(brand, 32)) return Reject("Marka geçersiz");

        var variants = new List<FeedVariant>();
        foreach (var item in element.Elements("variants").Elements("variant"))
        {
            var sku = item.Attribute("sku")?.Value.Trim() ?? "";
            var currency = item.Element("price")?.Attribute("currency")?.Value.Trim() ?? "";

            if (!IsCode(sku, 40)) return Reject("SKU boş veya geçersiz");
            if (variants.Any(v => v.Sku == sku)) return Reject($"{sku}: SKU üründe tekrar ediyor");
            if (!currencies.Contains(currency)) return Reject($"{sku}: para birimi bilinmiyor");

            if (!decimal.TryParse(Text(item, "price"), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var price))
                return Reject($"{sku}: fiyat sayı değil");
            if (price < 0) return Reject($"{sku}: fiyat negatif");
            if (price > MaxPrice) return Reject($"{sku}: fiyat çok büyük");

            if (!int.TryParse(Text(item, "stock"), NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out var stock))
                return Reject($"{sku}: stok geçerli bir tam sayı değil");
            if (stock < 0) return Reject($"{sku}: stok negatif");

            variants.Add(new FeedVariant(sku, price, currency, stock));
        }

        // Ürün fiyatı en ucuz varyanttan geldiği için varyantsız ürünün fiyatı olamaz.
        if (variants.Count == 0) return Reject("Ürünün varyantı yok");

        var product = new FeedProduct(code, name, category, brand, Text(element, "description"), variants);
        return new FeedRecord(number, code, product, null);
    }

    private static string Text(XElement parent, string name) => parent.Element(name)?.Value.Trim() ?? "";

    // Kod sütunları varchar olduğu için ASCII dışı karakterler veritabanında bozulurdu.
    private static bool IsCode(string value, int maxLength) =>
        value.Length > 0 && value.Length <= maxLength && value.All(char.IsAscii);
}
