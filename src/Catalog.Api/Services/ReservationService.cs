using Catalog.Api.Data;
using Catalog.Api.DTOs;
using Catalog.Api.Entity;
using Catalog.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Services;

/// <summary>
/// Stok doğruluğu uygulama belleğine değil, SQL Server'ın satır kilitlerine dayanır.
/// Bu yüzden kurallar uygulamanın birden fazla kopyası çalışırken de geçerlidir.
/// </summary>
public class ReservationService(CatalogDbContext db)
{
    public async Task<ReservationResult> CreateAsync(IEnumerable<ReservationItemRequest> items, CancellationToken ct)
    {
        // Tekrarlanan SKU'lar toplanır. Sıra önemlidir: bütün istekler satırları aynı
        // sırayla kilitlerse birbirini bekleyen iki istek (deadlock) oluşmaz.
        var lines = items
            .GroupBy(i => i.Sku.Trim())
            .Select(g => (Sku: g.Key, Quantity: g.Sum(i => (long)i.Quantity)))
            .OrderBy(l => l.Sku, StringComparer.Ordinal)
            .ToList();

        var reservation = new Reservation { Status = ReservationStatus.Pending, CreatedAt = DateTime.UtcNow };

        // Commit edilmeden çıkılırsa bütün ayırmalar geri alınır: ya hepsi ya hiçbiri.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        foreach (var (sku, quantity) in lines)
        {
            // Kontrol ve yazma tek UPDATE'tir. Aynı satırı isteyen ikinci istek kilitte bekler,
            // sonra koşulu güncel değerle yeniden değerlendirir.
            var reserved = quantity <= int.MaxValue && await db.Variants
                .Where(v => v.Sku == sku && v.OnHand - v.Reserved >= quantity)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Reserved, v => v.Reserved + (int)quantity), ct) == 1;

            if (!reserved)
            {
                return await db.Variants.AnyAsync(v => v.Sku == sku, ct)
                    ? new ReservationResult(ReservationOutcome.Conflict, Error: $"{sku}: stok yetersiz.")
                    : new ReservationResult(ReservationOutcome.NotFound, Error: $"{sku}: SKU bulunamadı.");
            }

            reservation.Items.Add(new ReservationItem { Sku = sku, Quantity = (int)quantity });
        }

        db.Reservations.Add(reservation);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new ReservationResult(ReservationOutcome.Success, reservation.Id, reservation.Status);
    }

    public Task<ReservationResult> ConfirmAsync(Guid id, CancellationToken ct) =>
        CompleteAsync(id, ReservationStatus.Confirmed, ct);

    public Task<ReservationResult> CancelAsync(Guid id, CancellationToken ct) =>
        CompleteAsync(id, ReservationStatus.Cancelled, ct);

    private async Task<ReservationResult> CompleteAsync(Guid id, ReservationStatus target, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Aynı anda gelen isteklerden yalnızca biri Pending satırı değiştirebilir; stoğu da o günceller.
        var completed = await db.Reservations
            .Where(r => r.Id == id && r.Status == ReservationStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, target), ct) == 1;

        if (!completed)
        {
            var current = await db.Reservations.Where(r => r.Id == id)
                .Select(r => (ReservationStatus?)r.Status).FirstOrDefaultAsync(ct);

            if (current is null)
                return new ReservationResult(ReservationOutcome.NotFound, Error: "Rezervasyon bulunamadı.");

            // Aynı işlemin tekrarı başarılı sayılır, stok değişmez.
            return current == target
                ? new ReservationResult(ReservationOutcome.Success, id, target)
                : new ReservationResult(ReservationOutcome.Conflict, Error: $"Rezervasyon zaten sonuçlandı: {current}.");
        }

        // Ayırmadaki sırayla kilitlenir (Sku sütunu BIN2 olduğu için sıralama C# ile aynıdır).
        var items = await db.ReservationItems.AsNoTracking()
            .Where(i => i.ReservationId == id).OrderBy(i => i.Sku).ToListAsync(ct);

        foreach (var item in items)
        {
            // Onayda ürün depodan çıkar, iptalde yalnızca ayırma kalkar.
            var shipped = target == ReservationStatus.Confirmed ? item.Quantity : 0;
            await db.Variants.Where(v => v.Sku == item.Sku).ExecuteUpdateAsync(s => s
                .SetProperty(v => v.OnHand, v => v.OnHand - shipped)
                .SetProperty(v => v.Reserved, v => v.Reserved - item.Quantity), ct);
        }

        await transaction.CommitAsync(ct);
        return new ReservationResult(ReservationOutcome.Success, id, target);
    }
}
