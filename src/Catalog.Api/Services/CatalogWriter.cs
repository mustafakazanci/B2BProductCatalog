using System.Data;
using Catalog.Api.Data;
using Catalog.Api.Models;
using Microsoft.Data.SqlClient;

namespace Catalog.Api.Services;

/// <summary>
/// Kayıtları partiler halinde yazar: önce geçici tablolara toplu kopyalar,
/// sonra tek transaction içinde asıl tablolara ekler veya günceller.
/// </summary>
public sealed class CatalogWriter(SqlConnection connection, Guid importId) : IDisposable
{
    private const int BatchSize = 1000;

    private readonly DataTable _products = NewTable(
        ("Code", typeof(string)), ("Name", typeof(string)), ("Category", typeof(string)),
        ("Brand", typeof(string)), ("Description", typeof(string)));

    private readonly DataTable _variants = NewTable(
        ("Sku", typeof(string)), ("ProductCode", typeof(string)), ("ListPrice", typeof(decimal)),
        ("Currency", typeof(string)), ("OnHand", typeof(int)));

    private readonly DataTable _errors = NewTable(
        ("ImportId", typeof(Guid)), ("RecordNumber", typeof(int)),
        ("ProductCode", typeof(string)), ("Reason", typeof(string)));

    private readonly HashSet<string> _codes = [];
    private readonly HashSet<string> _skus = [];
    private int _recordsRead;
    private int _invalidRecords;

    // Geçici tablolar bağlantıya özeldir. Collation açıkça yazılır, çünkü tempdb'ninki farklıdır.
    private const string PrepareSql = $"""
        CREATE TABLE #Products (
            Code varchar(32) COLLATE Latin1_General_100_BIN2 PRIMARY KEY,
            Name nvarchar(200) NOT NULL, Category varchar(32) NOT NULL,
            Brand varchar(32) NOT NULL, Description nvarchar(max) NOT NULL);
        CREATE TABLE #Variants (
            Sku varchar(40) COLLATE Latin1_General_100_BIN2 PRIMARY KEY,
            ProductCode varchar(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
            ListPrice decimal(18,4) NOT NULL, Currency char(3) NOT NULL, OnHand int NOT NULL);
        {PriceSql.CreateAffectedTable}
        """;

    private const string MergeSql = $"""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;

        -- Kurlar bu parti bitene kadar değişemez; yoksa parti eski kurla fiyat yazabilirdi.
        -- İlk adımdır: kur güncellemesi de önce kuru kilitler, böylece deadlock oluşmaz.
        DECLARE @rates int = (SELECT COUNT(*) FROM ExchangeRates WITH (HOLDLOCK));

        UPDATE p SET Name = s.Name, Category = s.Category, Brand = s.Brand
        FROM Products p JOIN #Products s ON s.Code = p.Code;

        INSERT Products (Code, Name, Category, Brand, PriceTry)
        SELECT s.Code, s.Name, s.Category, s.Brand, 0
        FROM #Products s WHERE NOT EXISTS (SELECT 1 FROM Products p WHERE p.Code = s.Code);

        UPDATE d SET Description = s.Description
        FROM ProductDescriptions d JOIN #Products s ON s.Code = d.ProductCode;

        INSERT ProductDescriptions (ProductCode, Description)
        SELECT s.Code, s.Description
        FROM #Products s WHERE NOT EXISTS (SELECT 1 FROM ProductDescriptions d WHERE d.ProductCode = s.Code);

        -- UNION: SKU başka bir üründen geliyorsa eski ürünün fiyatı da yenilenir.
        INSERT #Affected (ProductCode)
        SELECT Code FROM #Products
        UNION
        SELECT v.ProductCode FROM Variants v JOIN #Variants s ON s.Sku = v.Sku;

        -- Reserved bilerek güncellenmez: onu yalnızca rezervasyonlar değiştirir.
        UPDATE v SET ProductCode = s.ProductCode, ListPrice = s.ListPrice, Currency = s.Currency, OnHand = s.OnHand
        FROM Variants v JOIN #Variants s ON s.Sku = v.Sku;

        INSERT Variants (Sku, ProductCode, ListPrice, Currency, OnHand, Reserved)
        SELECT s.Sku, s.ProductCode, s.ListPrice, s.Currency, s.OnHand, 0
        FROM #Variants s WHERE NOT EXISTS (SELECT 1 FROM Variants v WHERE v.Sku = s.Sku);

        {PriceSql.Recalculate}

        UPDATE Imports SET RecordsRead = @recordsRead, InvalidRecords = @invalidRecords WHERE Id = @importId;

        COMMIT;

        TRUNCATE TABLE #Products;
        TRUNCATE TABLE #Variants;
        TRUNCATE TABLE #Affected;
        """;

    public async Task PrepareAsync(CancellationToken ct)
    {
        await using var command = new SqlCommand(PrepareSql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task AddAsync(FeedRecord record, CancellationToken ct)
    {
        // Partide aynı ürün veya SKU varsa önce parti yazılır. Böylece tekrarlar
        // dosya sırasıyla uygulanır ve son geçerli kayıt kalır.
        if (record.Product is { } next &&
            (_codes.Contains(next.Code) || next.Variants.Any(v => _skus.Contains(v.Sku))))
            await FlushAsync(ct);

        _recordsRead++;

        if (record.Product is { } product)
        {
            _codes.Add(product.Code);
            _products.Rows.Add(product.Code, product.Name, product.Category, product.Brand, product.Description);
            foreach (var v in product.Variants)
            {
                _skus.Add(v.Sku);
                _variants.Rows.Add(v.Sku, product.Code, v.Price, v.Currency, v.Stock);
            }
        }
        else
        {
            _invalidRecords++;
            var code = record.Code is { Length: > 64 } longCode ? longCode[..64] : record.Code;
            _errors.Rows.Add(importId, record.Number, code, record.Error);
        }

        if (_products.Rows.Count >= BatchSize || _errors.Rows.Count >= BatchSize)
            await FlushAsync(ct);
    }

    public async Task FlushAsync(CancellationToken ct)
    {
        await BulkCopyAsync(_errors, "ImportErrors", ct);
        await BulkCopyAsync(_products, "#Products", ct);
        await BulkCopyAsync(_variants, "#Variants", ct);

        await using var command = new SqlCommand(MergeSql, connection) { CommandTimeout = 120 };
        command.Parameters.AddWithValue("@importId", importId);
        command.Parameters.AddWithValue("@recordsRead", _recordsRead);
        command.Parameters.AddWithValue("@invalidRecords", _invalidRecords);
        await command.ExecuteNonQueryAsync(ct);

        _products.Clear();
        _variants.Clear();
        _errors.Clear();
        _codes.Clear();
        _skus.Clear();
    }

    private async Task BulkCopyAsync(DataTable table, string destination, CancellationToken ct)
    {
        if (table.Rows.Count == 0) return;

        using var bulk = new SqlBulkCopy(connection) { DestinationTableName = destination, BulkCopyTimeout = 120 };
        foreach (DataColumn column in table.Columns)
            bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        await bulk.WriteToServerAsync(table, ct);
    }

    private static DataTable NewTable(params (string Name, Type Type)[] columns)
    {
        var table = new DataTable();
        foreach (var (name, type) in columns) table.Columns.Add(name, type);
        return table;
    }

    public void Dispose()
    {
        _products.Dispose();
        _variants.Dispose();
        _errors.Dispose();
    }
}
