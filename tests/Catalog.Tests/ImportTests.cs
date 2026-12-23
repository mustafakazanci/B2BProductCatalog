using System.Net;
using System.Net.Http.Json;
using Catalog.Api.Data;
using Catalog.Api.Imports;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Tests;

[Collection("sql")]
public class ImportTests(SqlServerFixture sql)
{
    private readonly HttpClient _client = sql.App.CreateClient();
    private readonly string _code = "I" + Guid.NewGuid().ToString("N")[..20];

    [Fact]
    public async Task Imports_valid_products_and_records_rejected_ones()
    {
        var (id, result) = await ImportAsync(
            Product(_code, Variant("1", "10", "USD", 5), Variant("2", "300", "TRY", 7)) +
            Product(_code + "x", Variant("1", "-1", "TRY", 5)));

        Assert.Equal(new ImportResponse("Completed", 2, 1), result);
        await using var db = sql.CreateContext();
        Assert.Equal(300m, (await db.Products.SingleAsync(p => p.Code == _code)).PriceTry); // 10 USD = 400 TRY
        Assert.False(await db.Products.AnyAsync(p => p.Code == _code + "x"));
        var error = await db.ImportErrors.SingleAsync(e => e.ImportId == id);
        Assert.Equal((2, _code + "x"), (error.RecordNumber, error.ProductCode));
        Assert.Contains("negatif", error.Reason);
    }

    [Fact]
    public async Task Last_valid_record_wins_when_product_repeats()
    {
        await ImportAsync(
            Product(_code, Variant("1", "10", "TRY", 1)) +
            Product(_code, Variant("1", "20", "TRY", 2)) +
            Product(_code, Variant("1", "30", "XXX", 3)));

        await using var db = sql.CreateContext();
        Assert.Equal(20m, (await db.Products.SingleAsync(p => p.Code == _code)).PriceTry);
        Assert.Equal(2, (await db.Variants.SingleAsync(v => v.ProductCode == _code)).OnHand);
    }

    [Fact]
    public async Task Reimport_updates_without_duplicating()
    {
        await ImportAsync(Product(_code, Variant("1", "10", "TRY", 1)));
        await ImportAsync(Product(_code, Variant("1", "15", "TRY", 4)));

        await using var db = sql.CreateContext();
        Assert.Equal(15m, (await db.Products.SingleAsync(p => p.Code == _code)).PriceTry);
        Assert.Equal(4, (await db.Variants.SingleAsync(v => v.ProductCode == _code)).OnHand);
        Assert.Equal(1, await db.ProductDescriptions.CountAsync(d => d.ProductCode == _code));
    }

    [Fact]
    public async Task Interrupted_import_is_processed_again_from_start()
    {
        // Çöken bir kopyanın bıraktığı durum: Running satır, eski sayaçlar ve hata kaydı.
        var file = WriteFeed(Product(_code, Variant("1", "10", "TRY", 1)) + Product(_code + "x"));
        var import = new Import
        {
            FileName = file, Status = ImportStatus.Running, StartedAt = DateTime.UtcNow,
            RecordsRead = 99, InvalidRecords = 9
        };
        await using var db = sql.CreateContext();
        db.Add(import);
        db.Add(new ImportError { ImportId = import.Id, RecordNumber = 50, Reason = "eski deneme" });
        await db.SaveChangesAsync();

        Assert.Equal(new ImportResponse("Completed", 2, 1), await WaitAsync(import.Id));
        Assert.Equal(2, (await db.ImportErrors.AsNoTracking().SingleAsync(e => e.ImportId == import.Id)).RecordNumber);
        Assert.Equal(1, await db.Variants.CountAsync(v => v.ProductCode == _code));
    }

    [Fact]
    public async Task Moved_sku_updates_price_of_both_products()
    {
        await ImportAsync(Product(_code, Variant("1", "10", "TRY", 1), Variant("2", "50", "TRY", 1)));
        await ImportAsync(Product(_code + "y", $"""<variant sku="{_code}-1"><price currency="TRY">10</price><stock>1</stock></variant>"""));

        await using var db = sql.CreateContext();
        Assert.Equal(50m, (await db.Products.SingleAsync(p => p.Code == _code)).PriceTry);
        Assert.Equal(10m, (await db.Products.SingleAsync(p => p.Code == _code + "y")).PriceTry);
    }

    [Fact]
    public async Task Malformed_xml_fails_the_import()
    {
        var (_, result) = await ImportAsync(Product(_code, Variant("1", "10", "TRY", 1)) + "<product>");

        Assert.Equal("Failed", result.Status);
    }

    [Theory]
    [InlineData("../secret.xml", HttpStatusCode.BadRequest)]
    [InlineData("", HttpStatusCode.BadRequest)]
    [InlineData("missing.xml", HttpStatusCode.NotFound)]
    public async Task Rejects_invalid_file_name(string fileName, HttpStatusCode expected)
    {
        var response = await _client.PostAsJsonAsync("/imports", new { fileName });

        Assert.Equal(expected, response.StatusCode);
    }

    private async Task<(Guid Id, ImportResponse Result)> ImportAsync(string products)
    {
        var response = await _client.PostAsJsonAsync("/imports", new { fileName = WriteFeed(products) });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<StartImportResponse>())!.Id;
        return (id, await WaitAsync(id));
    }

    private async Task<ImportResponse> WaitAsync(Guid id)
    {
        for (var i = 0; i < 150; i++)
        {
            var result = await _client.GetFromJsonAsync<ImportResponse>($"/imports/{id}");
            if (result!.Status != "Running") return result;
            await Task.Delay(200);
        }
        throw new TimeoutException("Aktarım 30 saniyede bitmedi.");
    }

    private string WriteFeed(string products)
    {
        var name = Guid.NewGuid().ToString("N") + ".xml";
        File.WriteAllText(Path.Combine(sql.DataDirectory, name), $"<catalog>{products}</catalog>");
        return name;
    }

    private static string Product(string code, params string[] variants) =>
        $"""<product code="{code}"><name>Çanta</name><category>C1</category><brand>B1</brand><description>d</description><variants>{string.Concat(variants).Replace("{code}", code)}</variants></product>""";

    private static string Variant(string suffix, string price, string currency, int stock) =>
        "<variant sku=\"{code}-" + suffix + $"\"><price currency=\"{currency}\">{price}</price><stock>{stock}</stock></variant>";
}
