using System.Data;
using Catalog.Api.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Services;

public class RateService(CatalogDbContext db)
{
    private const string UpdateSql = $"""
        SET XACT_ABORT ON;
        {PriceSql.CreateAffectedTable}
        BEGIN TRANSACTION;

        -- TABLOCKX: kur güncellemeleri sırayla çalışır ve süren aktarım partisi beklenir.
        -- Yoksa USD ve EUR aynı anda değişince fiyat, diğer kurun eski değeriyle hesaplanabilirdi.
        UPDATE ExchangeRates WITH (TABLOCKX) SET Rate = @rate WHERE Currency = @currency;
        DECLARE @updated int = @@ROWCOUNT;

        INSERT #Affected (ProductCode)
        SELECT DISTINCT ProductCode FROM Variants WHERE Currency = @currency;

        {PriceSql.Recalculate}

        COMMIT;
        SELECT @updated;
        """;

    /// <summary>
    /// Kuru ve ondan etkilenen ürün fiyatlarını tek transaction'da günceller.
    /// Para birimi bilinmiyorsa false döner.
    /// </summary>
    public async Task<bool> UpdateAsync(string currency, decimal rate, CancellationToken ct)
    {
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(ct);

        await using var command = new SqlCommand(UpdateSql, connection) { CommandTimeout = 120 };
        // Tür açıkça verilir: varsayılan nvarchar, char(3) sütunda dönüşüme ve taramaya yol açar.
        command.Parameters.Add(new SqlParameter("@currency", SqlDbType.VarChar) { Value = currency });
        command.Parameters.AddWithValue("@rate", rate);
        return (int)(await command.ExecuteScalarAsync(ct))! == 1;
    }
}
