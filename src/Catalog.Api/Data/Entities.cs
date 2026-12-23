namespace Catalog.Api.Data;

public class Product
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public required string Brand { get; set; }

    /// <summary>En ucuz varyantın TRY karşılığı. Kur veya varyant değişince yeniden hesaplanır.</summary>
    public decimal PriceTry { get; set; }
}

/// <summary>Uzun metin, listeleme sorgularına yük olmaması için ayrı tabloda tutulur.</summary>
public class ProductDescription
{
    public required string ProductCode { get; set; }
    public required string Description { get; set; }
}

public class Variant
{
    public required string Sku { get; set; }
    public required string ProductCode { get; set; }
    public decimal ListPrice { get; set; }
    public required string Currency { get; set; }
    public int OnHand { get; set; }
    public int Reserved { get; set; }
}

public class ExchangeRate
{
    public required string Currency { get; set; }
    public decimal Rate { get; set; }
}

public enum ImportStatus { Running, Completed, Failed }

public class Import
{
    public Guid Id { get; set; }
    public required string FileName { get; set; }
    public ImportStatus Status { get; set; }
    public int RecordsRead { get; set; }
    public int InvalidRecords { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public string? Error { get; set; }
}

public class ImportError
{
    public long Id { get; set; }
    public Guid ImportId { get; set; }

    /// <summary>Kaydın dosyadaki sırası (1'den başlar).</summary>
    public int RecordNumber { get; set; }
    public string? ProductCode { get; set; }
    public required string Reason { get; set; }
}

public enum ReservationStatus { Pending, Confirmed, Cancelled }

public class Reservation
{
    public Guid Id { get; set; }
    public ReservationStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<ReservationItem> Items { get; set; } = [];
}

public class ReservationItem
{
    public Guid ReservationId { get; set; }
    public required string Sku { get; set; }
    public int Quantity { get; set; }
}
