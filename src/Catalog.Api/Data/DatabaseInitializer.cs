using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Data;

public static class DatabaseInitializer
{
    /// <summary>
    /// Şemayı günceller. EF Core 8 eş zamanlı migration'ı engellemediği için,
    /// uygulamanın birden fazla kopyası açılırsa sırayla girmeleri kilitle sağlanır.
    /// </summary>
    public static async Task MigrateAsync(CatalogDbContext db)
    {
        // Kilit master'da alınır: ilk açılışta Catalog veritabanı henüz yoktur.
        // Pooling kapalı: bağlantı kapanınca oturum ve kilit de hemen biter.
        var master = new SqlConnectionStringBuilder(db.Database.GetConnectionString())
        {
            InitialCatalog = "master",
            Pooling = false
        };

        await using var connection = new SqlConnection(master.ConnectionString);
        await connection.OpenAsync();

        if (!await SqlLock.TryAcquireAsync(connection, "Catalog.Migrate", TimeSpan.FromSeconds(60)))
            throw new TimeoutException("Migration kilidi 60 saniye içinde alınamadı.");

        await db.Database.MigrateAsync();
    }
}
