namespace Catalog.Api.Data;

public static class PriceSql
{
    public const string CreateAffectedTable =
        "CREATE TABLE #Affected (ProductCode varchar(32) COLLATE Latin1_General_100_BIN2 PRIMARY KEY);";

    /// <summary>
    /// #Affected tablosundaki ürünlerin TRY fiyatını en ucuz varyanttan yeniden hesaplar.
    /// TRY dönüşümü ve yuvarlama yalnızca burada yapılır.
    /// </summary>
    public const string Recalculate = """
        UPDATE p
        SET PriceTry = x.PriceTry
        FROM Products p
        JOIN (
            SELECT v.ProductCode, MIN(CAST(ROUND(v.ListPrice * r.Rate, 2) AS decimal(18,2))) AS PriceTry
            FROM #Affected a
            JOIN Variants v ON v.ProductCode = a.ProductCode
            JOIN ExchangeRates r ON r.Currency = v.Currency
            GROUP BY v.ProductCode
        ) x ON x.ProductCode = p.Code;
        """;
}
