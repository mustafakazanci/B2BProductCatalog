using System.Net;
using System.Net.Http.Json;
using Catalog.Api.DTOs;
using Catalog.Api.Entity;

namespace Catalog.Tests;

[Collection("sql")]
public class ReservationTests(SqlServerFixture sql)
{
    // İstekler sırayla iki uygulama kopyasına gönderilir.
    private readonly HttpClient[] _copies = [sql.App.CreateClient(), sql.SecondApp.CreateClient()];
    private HttpClient Client => _copies[0];

    [Fact]
    public async Task Confirm_reduces_onHand_and_reserved()
    {
        var sku = await AddVariantAsync(stock: 10);
        var id = await ReserveAsync((sku, 4));
        Assert.Equal(new StockResponse(10, 4, 6), await StockAsync(sku));

        Assert.Equal(HttpStatusCode.OK, await PostAsync(Client, id, "confirm"));

        Assert.Equal(new StockResponse(6, 0, 6), await StockAsync(sku));
    }

    [Fact]
    public async Task Cancel_reduces_only_reserved()
    {
        var sku = await AddVariantAsync(stock: 10);
        var id = await ReserveAsync((sku, 4));

        Assert.Equal(HttpStatusCode.OK, await PostAsync(Client, id, "cancel"));

        Assert.Equal(new StockResponse(10, 0, 10), await StockAsync(sku));
    }

    [Theory]
    [InlineData("confirm", "cancel", 6)]
    [InlineData("cancel", "confirm", 10)]
    public async Task Reservation_is_completed_only_once(string first, string opposite, int expectedOnHand)
    {
        var sku = await AddVariantAsync(stock: 10);
        var id = await ReserveAsync((sku, 4));
        await PostAsync(Client, id, first);

        Assert.Equal(HttpStatusCode.OK, await PostAsync(Client, id, first));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(Client, id, opposite));

        Assert.Equal(new StockResponse(expectedOnHand, 0, expectedOnHand), await StockAsync(sku));
    }

    [Fact]
    public async Task Reserves_all_items_or_none()
    {
        var (plenty, scarce) = (await AddVariantAsync(stock: 10), await AddVariantAsync(stock: 1));

        // İki sıralama da denenir: hangi SKU önce işlenirse işlensin sonuç aynı olmalı.
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(Client, (plenty, 1), (scarce, 2))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(Client, (scarce, 1), (plenty, 11))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(Client, (plenty, 1), ("~yok", 1))).StatusCode);

        Assert.Equal(new StockResponse(10, 0, 10), await StockAsync(plenty));
        Assert.Equal(new StockResponse(1, 0, 1), await StockAsync(scarce));
    }

    [Fact]
    public async Task Repeated_sku_quantities_are_summed()
    {
        var sku = await AddVariantAsync(stock: 10);

        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(Client, (sku, 6), (sku, 5))).StatusCode);
        await ReserveAsync((sku, 6), (sku, 4));

        Assert.Equal(new StockResponse(10, 10, 0), await StockAsync(sku));
    }

    [Theory]
    [InlineData("""{"items":[]}""")]
    [InlineData("""{"items":[null]}""")]
    [InlineData("""{}""")]
    [InlineData("""{"items":[{"sku":"A","quantity":0}]}""")]
    [InlineData("""{"items":[{"sku":"A","quantity":-1}]}""")]
    [InlineData("""{"items":[{"quantity":1}]}""")]
    public async Task Rejects_invalid_request(string body)
    {
        var response = await Client.PostAsync("/reservations",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_ids_return_not_found()
    {
        Assert.Equal(HttpStatusCode.NotFound, await PostAsync(Client, Guid.NewGuid(), "confirm"));
        Assert.Equal(HttpStatusCode.NotFound, await PostAsync(Client, Guid.NewGuid(), "cancel"));
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/variants/yok/stock")).StatusCode);
    }

    [Fact]
    public async Task Concurrent_requests_cannot_oversell_last_stock()
    {
        var sku = await AddVariantAsync(stock: 10);

        var responses = await Task.WhenAll(Enumerable.Range(0, 60)
            .Select(i => SendAsync(_copies[i % 2], (sku, 1))));

        Assert.Equal(10, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(50, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(new StockResponse(10, 10, 0), await StockAsync(sku));
    }

    [Fact]
    public async Task Opposite_item_order_does_not_deadlock()
    {
        var (a, b) = (await AddVariantAsync(stock: 1000), await AddVariantAsync(stock: 1000));

        var responses = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => i % 2 == 0
            ? SendAsync(_copies[0], (a, 1), (b, 1))
            : SendAsync(_copies[1], (b, 1), (a, 1))));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(new StockResponse(1000, 100, 900), await StockAsync(a));
        Assert.Equal(new StockResponse(1000, 100, 900), await StockAsync(b));
    }

    [Fact]
    public async Task Concurrent_confirm_and_cancel_have_single_winner()
    {
        var sku = await AddVariantAsync(stock: 100);
        var confirmed = 0;

        for (var round = 0; round < 20; round++)
        {
            var id = await ReserveAsync((sku, 1));
            var actions = new[] { "confirm", "cancel", "confirm", "cancel" };
            var codes = await Task.WhenAll(actions.Select((action, i) => PostAsync(_copies[i / 2], id, action)));

            // Kazanan işlemin iki isteği de 200, diğerinin iki isteği de 409 almalı.
            Assert.Equal(codes[0], codes[2]);
            Assert.Equal(codes[1], codes[3]);
            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], codes[..2].Order());
            if (codes[0] == HttpStatusCode.OK) confirmed++;
        }

        Assert.Equal(new StockResponse(100 - confirmed, 0, 100 - confirmed), await StockAsync(sku));
    }

    private async Task<string> AddVariantAsync(int stock)
    {
        var code = "R" + Guid.NewGuid().ToString("N")[..20];
        await using var db = sql.CreateContext();
        db.Add(new Product { Code = code, Name = "Test", Category = "C001", Brand = "B001", PriceTry = 10 });
        db.Add(new Variant { Sku = code + "-1", ProductCode = code, ListPrice = 10, Currency = "TRY", OnHand = stock });
        await db.SaveChangesAsync();
        return code + "-1";
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, params (string Sku, int Quantity)[] items) =>
        client.PostAsJsonAsync("/reservations", new { items = items.Select(i => new { sku = i.Sku, quantity = i.Quantity }) });

    private async Task<Guid> ReserveAsync(params (string Sku, int Quantity)[] items)
    {
        var response = await SendAsync(Client, items);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var reservation = await response.Content.ReadFromJsonAsync<ReservationResponse>();
        Assert.Equal("Pending", reservation!.Status);
        return reservation.Id;
    }

    private static async Task<HttpStatusCode> PostAsync(HttpClient client, Guid id, string action) =>
        (await client.PostAsync($"/reservations/{id}/{action}", null)).StatusCode;

    private async Task<StockResponse?> StockAsync(string sku) =>
        await Client.GetFromJsonAsync<StockResponse>($"/variants/{sku}/stock");
}
