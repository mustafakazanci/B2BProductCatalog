namespace Catalog.Api.Entity;

public class ImportError
{
    public long Id { get; set; }
    public Guid ImportId { get; set; }

    /// <summary>Kaydın dosyadaki sırası (1'den başlar).</summary>
    public int RecordNumber { get; set; }
    public string? ProductCode { get; set; }
    public required string Reason { get; set; }
}
