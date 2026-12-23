using Catalog.Api.Data;
using Catalog.Api.Entity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Services;

/// <summary>
/// Running durumundaki aktarımları sırayla işler. Kuyruk veritabanıdır: kopya çökerse
/// aktarım Running kalır, çalışan ilk kopya onu baştan işler.
/// </summary>
public class ImportWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<ImportWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = false;
            try
            {
                processed = await TryProcessNextAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Aktarım kuyruğu işlenemedi, yeniden denenecek");
            }

            if (!processed)
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }

    private async Task<bool> TryProcessNextAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var waiting = db.Imports.AsNoTracking()
            .Where(i => i.Status == ImportStatus.Running).OrderBy(i => i.StartedAt);

        if (!await waiting.AnyAsync(ct)) return false;

        // Kilit ve yazma aynı bağlantıdadır: bağlantı koparsa ikisi birlikte biter.
        var settings = new SqlConnectionStringBuilder(db.Database.GetConnectionString()) { Pooling = false };
        await using var connection = new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync(ct);
        if (!await SqlLock.TryAcquireAsync(connection, "Catalog.Import", TimeSpan.Zero, ct)) return false;

        // Kilit beklenirken başka bir kopya işi bitirmiş olabilir, bu yüzden yeniden okunur.
        var import = await waiting.FirstOrDefaultAsync(ct);
        if (import is null) return false;

        string? error = null;
        try
        {
            await ProcessAsync(db, connection, import, ct);
        }
        // Uygulama kapanıyorsa aktarım Running bırakılır ve açılışta baştan işlenir.
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Aktarım {ImportId} başarısız", import.Id);
            error = ex.Message;
        }

        var status = error is null ? ImportStatus.Completed : ImportStatus.Failed;
        await db.Imports.Where(i => i.Id == import.Id).ExecuteUpdateAsync(s => s
            .SetProperty(i => i.Status, status)
            .SetProperty(i => i.Error, error)
            .SetProperty(i => i.FinishedAt, DateTime.UtcNow), ct);
        logger.LogInformation("Aktarım {ImportId} bitti: {Status}", import.Id, status);
        return true;
    }

    private async Task ProcessAsync(CatalogDbContext db, SqlConnection connection, Import import, CancellationToken ct)
    {
        // Önceki yarım denemenin hata kayıtları silinir; ürünler zaten üzerine yazılır.
        await db.ImportErrors.Where(e => e.ImportId == import.Id).ExecuteDeleteAsync(ct);
        var currencies = (await db.ExchangeRates.Select(r => r.Currency).ToListAsync(ct)).ToHashSet();

        await using var file = File.OpenRead(Path.Combine(configuration["DataDirectory"]!, import.FileName));
        using var writer = new CatalogWriter(connection, import.Id);
        await writer.PrepareAsync(ct);

        foreach (var record in FeedReader.Read(file, currencies))
            await writer.AddAsync(record, ct);

        await writer.FlushAsync(ct);
    }
}
