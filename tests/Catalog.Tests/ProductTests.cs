using System.Net;
using System.Net.Http.Json;
using Catalog.Api.DTOs;
using Catalog.Api.Entity;

namespace Catalog.Tests;

[Collection("sql")]
public class ProductTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly HttpClient _client = sql.App.CreateClient();
    private readonly string _category = "K" + Guid.NewGuid().ToString("N")[..20];
    private readonly string _prefix = "L" + Guid.NewGuid().ToString("N")[..20];

    // Bu kategoride: A=30 (B1), B=10 (B1), C=20 (B2), D=10 (B2), E=20.01 (B1)
    public async Task InitializeAsync()
    {
        await using var db = sql.CreateContext();
        db.AddRange(
            NewProduct("A", "B1", 30m), NewProduct("B", "B1", 10m), NewProduct("C", "B2", 20m),
            NewProduct("D", "B2", 10m), NewProduct("E", "B1", 20.01m));
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData("", "ABCDE")]                         // sort yoksa code sırası
    [InlineData("&sort=price_asc", "BDCEA")]          // B ve D eşit: code sırası
    [InlineData("&sort=price_desc", "AECBD")]         // eşitlikte code yine artan
    [InlineData("&brand=B1&sort=price_asc", "BEA")]
    [InlineData("&minPrice=20&sort=price_asc", "CEA")]
    [InlineData("&maxPrice=20&sort=price_asc", "BDC")]
    [InlineData("&minPrice=20&maxPrice=20", "C")]
    [InlineData("&brand=B1&minPrice=10.01&maxPrice=29.99", "E")]
    [InlineData("&brand=yok", "")]
    public async Task Filters_and_sorts(string query, string expected)
    {
        var result = await ListAsync(query);

        Assert.Equal(expected, string.Concat(result.Items.Select(i => i.Code[^1])));
        Assert.Equal(expected.Length, result.TotalCount);
    }

    [Fact]
    public async Task Pages_do_not_overlap_and_total_count_covers_all_pages()
    {
        var pages = new List<ProductListResponse>();
        for (var page = 1; page <= 4; page++)
            pages.Add(await ListAsync($"&sort=price_desc&page={page}&pageSize=2"));

        Assert.Equal([2, 2, 1, 0], pages.Select(p => p.Items.Count));
        Assert.All(pages, p => Assert.Equal(5, p.TotalCount));
        Assert.Equal("AECBD", string.Concat(pages.SelectMany(p => p.Items).Select(i => i.Code[^1])));
    }

    [Fact]
    public async Task Response_has_expected_shape()
    {
        var json = await _client.GetStringAsync($"/products?category={_category}&minPrice=30");

        Assert.Equal(
            $$"""{"items":[{"code":"{{_prefix}}A","name":"Çanta","category":"{{_category}}","brand":"B1","price":30.00}],"totalCount":1}""",
            System.Text.RegularExpressions.Regex.Unescape(json));
    }

    [Theory]
    [InlineData("pageSize=101")]
    [InlineData("pageSize=0")]
    [InlineData("page=0")]
    [InlineData("page=2147483647")]
    [InlineData("sort=name")]
    [InlineData("minPrice=abc")]
    [InlineData("minPrice=99999999999999999999")]
    public async Task Rejects_invalid_query(string query)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/products?" + query)).StatusCode);
    }

    private async Task<ProductListResponse> ListAsync(string query) =>
        (await _client.GetFromJsonAsync<ProductListResponse>($"/products?category={_category}{query}"))!;

    private Product NewProduct(string suffix, string brand, decimal price) =>
        new() { Code = _prefix + suffix, Name = "Çanta", Category = _category, Brand = brand, PriceTry = price };
}
