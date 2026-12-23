using System.Net;
using System.Net.Http.Json;
using Catalog.Api.DTOs;
using Catalog.Api.Entity;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Tests;

[Collection("sql")]
public class RateTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly HttpClient[] _copies = [sql.App.CreateClient(), sql.SecondApp.CreateClient()];
    private readonly string _category = "K" + Guid.NewGuid().ToString("N")[..20];

    public Task InitializeAsync() => Task.CompletedTask;

    // Veritabanı testler arasında ortaktır; başlangıç kurları geri yüklenir.
    public async Task DisposeAsync()
    {
        await PutAsync("USD", 40);
        await PutAsync("EUR", 45);
    }

    [Fact]
    public async Task New_rate_is_reflected_in_price_filter_and_sort()
    {
        // 10 USD, 40 kurunda 405 TRY'den ucuz, 41.25 kurunda pahalıdır: sıraları yer değiştirir.
        await AddProductAsync("usd", (10m, "USD"));
        await AddProductAsync("try", (405m, "TRY"));
        await PutAsync("USD", 40);
        Assert.Equal([("usd", 400m), ("try", 405m)], await ListAsync("sort=price_asc"));

        Assert.Equal(HttpStatusCode.OK, await PutAsync("USD", 41.25m));

        Assert.Equal([("try", 405m), ("usd", 412.5m)], await ListAsync("sort=price_asc"));
        Assert.Equal([("usd", 412.5m)], await ListAsync("minPrice=410"));
    }

    [Fact]
    public async Task Price_comes_from_cheapest_variant_and_rounds_half_up()
    {
        await AddProductAsync("mix", (10m, "USD"), (405m, "TRY"));
        await AddProductAsync("half", (0.10m, "USD"));

        await PutAsync("USD", 41.25m);

        // 10 USD = 412.50 olunca en ucuz varyant TRY olur. 0.10 × 41.25 = 4.125 -> 4.13
        Assert.Equal([("half", 4.13m), ("mix", 405m)], await ListAsync("sort=price_asc"));
    }

    [Theory]
    [InlineData("USD", "0", HttpStatusCode.BadRequest)]
    [InlineData("USD", "-1", HttpStatusCode.BadRequest)]
    [InlineData("USD", "0.0000001", HttpStatusCode.BadRequest)]
    [InlineData("USD", "null", HttpStatusCode.BadRequest)]
    [InlineData("TRY", "2", HttpStatusCode.BadRequest)]
    [InlineData("try", "2", HttpStatusCode.BadRequest)]
    [InlineData("GBP", "50", HttpStatusCode.NotFound)]
    [InlineData("USDX", "50", HttpStatusCode.NotFound)]
    public async Task Rejects_invalid_rate(string currency, string rate, HttpStatusCode expected)
    {
        var response = await _copies[0].PutAsync($"/rates/{currency}",
            new StringContent($$"""{"rate":{{rate}}}""", System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Rate_change_waits_for_another_uncommitted_rate_change()
    {
        await AddProductAsync("both", (10m, "USD"), (9m, "EUR"));

        // Çakışma şansa bırakılmaz: başka bir kopyanın bitmemiş USD güncellemesi elle açık tutulur.
        await using var db = sql.CreateContext();
        await using var otherCopy = await db.Database.BeginTransactionAsync();
        await db.ExchangeRates.Where(r => r.Currency == "USD")
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Rate, 20m));

        var eurChange = PutAsync("EUR", 50);
        var finishedEarly = await Task.WhenAny(eurChange, Task.Delay(1000)) == eurChange;
        await otherCopy.CommitAsync();

        Assert.False(finishedEarly, "EUR değişimi, USD değişimi bitmeden eski USD kuruyla hesaplandı.");
        Assert.Equal(HttpStatusCode.OK, await eurChange);
        Assert.Equal([("both", 200m)], await ListAsync("")); // min(10 × 20, 9 × 50)
    }

    [Fact]
    public async Task Prices_stay_consistent_when_rate_changes_during_import()
    {
        var products = string.Concat(Enumerable.Range(0, 6000).Select(i =>
            $"""<product code="{_category}-{i}"><name>n</name><category>{_category}</category><brand>b</brand><variants><variant sku="{_category}-{i}-1"><price currency="USD">{i + 1}</price><stock>1</stock></variant></variants></product>"""));
        await File.WriteAllTextAsync(Path.Combine(sql.DataDirectory, _category + ".xml"), $"<catalog>{products}</catalog>");
        var started = await _copies[0].PostAsJsonAsync("/imports", new { fileName = _category + ".xml" });
        var id = (await started.Content.ReadFromJsonAsync<StartImportResponse>())!.Id;

        var changes = 0;
        ImportResponse import;
        do
        {
            Assert.Equal(HttpStatusCode.OK, await PutAsync("USD", 30 + changes++ % 20));
            import = (await _copies[0].GetFromJsonAsync<ImportResponse>($"/imports/{id}"))!;
        } while (import.Status == "Running");

        Assert.Equal(new ImportResponse("Completed", 6000, 0), import);
        Assert.Equal(0, await CountStalePricesAsync());
    }

    /// <summary>Saklanan fiyatı, güncel kurlarla hesaplanandan farklı olan ürün sayısı.</summary>
    private async Task<int> CountStalePricesAsync()
    {
        await using var db = sql.CreateContext();
        return await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS Value FROM Products p
            WHERE p.Category = {_category} AND p.PriceTry <> (
                SELECT MIN(ROUND(v.ListPrice * r.Rate, 2)) FROM Variants v
                JOIN ExchangeRates r ON r.Currency = v.Currency WHERE v.ProductCode = p.Code)
            """).SingleAsync();
    }

    private async Task<List<(string, decimal)>> ListAsync(string query)
    {
        var result = await _copies[1].GetFromJsonAsync<ProductListResponse>($"/products?category={_category}&{query}");
        return result!.Items.Select(i => (i.Code.Split('-')[1], i.Price)).ToList();
    }

    private async Task<HttpStatusCode> PutAsync(string currency, decimal rate, HttpClient? client = null) =>
        (await (client ?? _copies[0]).PutAsJsonAsync($"/rates/{currency}", new { rate })).StatusCode;

    private async Task AddProductAsync(string suffix, params (decimal Price, string Currency)[] variants)
    {
        await using var db = sql.CreateContext();
        AddProduct(db, $"{_category}-{suffix}", variants);
        await db.SaveChangesAsync();
    }

    private void AddProduct(DbContext db, string code, params (decimal Price, string Currency)[] variants)
    {
        // USD ve EUR fiyatlarını testteki kur isteği hesaplar.
        var priceTry = variants.Where(v => v.Currency == "TRY").Select(v => v.Price).DefaultIfEmpty().Min();
        db.Add(new Product { Code = code, Name = "Test", Category = _category, Brand = "B1", PriceTry = priceTry });
        for (var i = 0; i < variants.Length; i++)
            db.Add(new Variant
            {
                Sku = $"{code}-{i}", ProductCode = code, ListPrice = variants[i].Price, Currency = variants[i].Currency
            });
    }
}
