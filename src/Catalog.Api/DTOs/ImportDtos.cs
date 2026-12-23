using System.ComponentModel.DataAnnotations;

namespace Catalog.Api.DTOs;

public record StartImportRequest([StringLength(260)] string FileName);
public record StartImportResponse(Guid Id);
public record ImportResponse(string Status, int RecordsRead, int InvalidRecords);
