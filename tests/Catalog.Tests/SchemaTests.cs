using Catalog.Api.Data;
using Catalog.Api.Entity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Tests;

[Collection("sql")]
public class SchemaTests(SqlServerFixture sql)
{
    [Theory]
    [InlineData(-1, 0, "CK_Variants_OnHand")]
    [InlineData(5, 6, "CK_Variants_Reserved")]
    [InlineData(5, -1, "CK_Variants_Reserved")]
    public async Task Database_rejects_invalid_stock(int onHand, int reserved, string constraint)
    {
        await using var db = sql.CreateContext();
        var code = NewCode();
        db.Add(NewProduct(code));
        db.Add(new Variant
        {
            Sku = code + "-1", ProductCode = code, ListPrice = 10, Currency = "TRY",
            OnHand = onHand, Reserved = reserved
        });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Contains(constraint, Assert.IsType<SqlException>(error.InnerException).Message);
    }

    [Fact]
    public async Task Codes_differing_only_by_case_are_different_products()
    {
        await using var db = sql.CreateContext();
        var code = NewCode();
        db.AddRange(NewProduct(code + "-a"), NewProduct(code + "-A"));
        await db.SaveChangesAsync();

        Assert.Equal(1, await db.Products.CountAsync(p => p.Code == code + "-a"));
        Assert.Equal(2, await db.Products.CountAsync(p => p.Code.StartsWith(code)));
    }

    [Fact]
    public async Task Concurrent_startups_create_schema_once()
    {
        // Var olmayan yeni bir veritabanı: her kopya onu kendisinin oluşturması gerektiğini görür.
        var database = "Startup_" + Guid.NewGuid().ToString("N");

        await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var copy = sql.CreateContext(database);
            await DatabaseInitializer.MigrateAsync(copy);
        }));

        await using var db = sql.CreateContext(database);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var rates = await db.ExchangeRates.ToDictionaryAsync(r => r.Currency, r => r.Rate);
        Assert.Equal(new Dictionary<string, decimal> { ["TRY"] = 1, ["USD"] = 40, ["EUR"] = 45 }, rates);
    }

    private static string NewCode() => "T" + Guid.NewGuid().ToString("N")[..20];

    private static Product NewProduct(string code) =>
        new() { Code = code, Name = "Test", Category = "C001", Brand = "B001", PriceTry = 10 };
}
