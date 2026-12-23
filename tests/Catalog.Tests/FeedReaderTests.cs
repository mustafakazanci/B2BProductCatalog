using System.Text;
using Catalog.Api.Models;
using Catalog.Api.Services;

namespace Catalog.Tests;

public class FeedReaderTests
{
    private static readonly HashSet<string> Currencies = ["TRY", "USD", "EUR"];

    [Fact]
    public void Reads_adjacent_products_without_skipping()
    {
        var records = Read(Product("P1") + Product("P2") + Product("P3"));

        Assert.Equal(["P1", "P2", "P3"], records.Select(r => r.Product!.Code));
        Assert.Equal([1, 2, 3], records.Select(r => r.Number));
    }

    [Theory]
    [InlineData("", "10", "TRY", "5", "adı boş")]
    [InlineData("Kalem", "-10", "TRY", "5", "fiyat negatif")]
    [InlineData("Kalem", "abc", "TRY", "5", "fiyat sayı değil")]
    [InlineData("Kalem", "10", "XXX", "5", "para birimi")]
    [InlineData("Kalem", "10", "TRY", "yok", "stok geçerli")]
    [InlineData("Kalem", "10", "TRY", "-5", "stok negatif")]
    public void Rejects_whole_product_with_reason(string name, string price, string currency, string stock, string reason)
    {
        var record = Assert.Single(Read(Product("P1", name, price, currency, stock)));

        Assert.Null(record.Product);
        Assert.Contains(reason, record.Error);
    }

    [Fact]
    public void Parses_price_independently_of_server_culture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
        try
        {
            Assert.Equal(12.50m, Read(Product("P1", price: "12.50"))[0].Product!.Variants[0].Price);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    private static List<FeedRecord> Read(string products) =>
        FeedReader.Read(new MemoryStream(Encoding.UTF8.GetBytes($"<catalog>{products}</catalog>")), Currencies).ToList();

    private static string Product(
        string code, string name = "Kalem", string price = "10", string currency = "TRY", string stock = "5") =>
        $"""<product code="{code}"><name>{name}</name><category>C1</category><brand>B1</brand><description>d</description><variants><variant sku="{code}-1"><price currency="{currency}">{price}</price><stock>{stock}</stock></variant></variants></product>""";
}
