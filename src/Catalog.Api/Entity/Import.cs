namespace Catalog.Api.Entity;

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
