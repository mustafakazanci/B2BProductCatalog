using System.ComponentModel.DataAnnotations;
using Catalog.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Imports;

public record StartImportRequest([StringLength(260)] string FileName);
public record StartImportResponse(Guid Id);
public record ImportResponse(string Status, int RecordsRead, int InvalidRecords);

[ApiController]
[Route("imports")]
public class ImportsController(CatalogDbContext db, IConfiguration configuration) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Start(StartImportRequest request, CancellationToken ct)
    {
        var directory = Path.GetFullPath(configuration["DataDirectory"]!);
        var path = Path.GetFullPath(Path.Combine(directory, request.FileName));

        // "../" gibi adlarla veri klasörünün dışındaki dosyalara erişilmesini önler.
        if (!path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return Problem("Dosya veri klasörünün dışında olamaz.", statusCode: StatusCodes.Status400BadRequest);
        if (!System.IO.File.Exists(path))
            return Problem("Dosya bulunamadı.", statusCode: StatusCodes.Status404NotFound);

        // Satır, ImportWorker için kuyruk kaydıdır.
        var import = new Import
        {
            FileName = request.FileName,
            Status = ImportStatus.Running,
            StartedAt = DateTime.UtcNow
        };
        db.Imports.Add(import);
        await db.SaveChangesAsync(ct);

        return AcceptedAtAction(nameof(Get), new { id = import.Id }, new StartImportResponse(import.Id));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ImportResponse>> Get(Guid id, CancellationToken ct)
    {
        var import = await db.Imports.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        return import is null
            ? NotFound()
            : new ImportResponse(import.Status.ToString(), import.RecordsRead, import.InvalidRecords);
    }
}
