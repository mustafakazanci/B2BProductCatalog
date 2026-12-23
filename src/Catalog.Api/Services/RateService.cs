using System.Data;
using Catalog.Api.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Services;

public class RateService(CatalogDbContext db)
{
    // Yalnızca bu para biriminde varyantı olan ürünler. Fiyat formülü aktarımla ortaktır.
    private const string RecalculateSql = $"""
        {PriceSql.CreateAffectedTable}

        INSERT #Affected (ProductCode)
        SELECT DISTINCT ProductCode FROM Variants WHERE Currency = @currency;

        {PriceSql.Recalculate}
        """;

    /// <summary>
    /// Kuru ve ondan etkilenen ürün fiyatlarını tek transaction'da günceller.
    /// Para birimi bilinmiyorsa false döner.
    /// </summary>
    public async Task<bool> UpdateAsync(string currency, decimal rate, CancellationToken ct)
    {
        db.Database.SetCommandTimeout(120);

        // Commit edilmeden çıkılırsa kur da fiyatlar da eski haline döner.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Kilit commit'e kadar sürer: kur güncellemeleri sırayla çalışır ve süren aktarım partisi
        // beklenir. Yoksa USD ve EUR aynı anda değişince fiyat, diğer kurun eski değeriyle
        // hesaplanabilirdi. LINQ'te kilit ipucu olmadığı için SQL ile yazılır.
        await db.Database.ExecuteSqlRawAsync("SELECT COUNT(*) FROM ExchangeRates WITH (TABLOCKX, HOLDLOCK)", ct);

        var updated = await db.ExchangeRates
            .Where(r => r.Currency == currency)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Rate, rate), ct);
        if (updated == 0) return false;

        // Tür açıkça verilir: varsayılan nvarchar, char(3) sütunda gereksiz dönüşüme yol açar.
        var parameter = new SqlParameter("@currency", SqlDbType.VarChar) { Value = currency };
        await db.Database.ExecuteSqlRawAsync(RecalculateSql, [parameter], ct);

        await transaction.CommitAsync(ct);
        return true;
    }
}
