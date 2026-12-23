using Catalog.Api.DTOs;
using Catalog.Api.Models;
using Catalog.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Catalog.Api.Controllers;

[ApiController]
[Route("reservations")]
public class ReservationsController(ReservationService reservations) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateReservationRequest request, CancellationToken ct)
    {
        // Otomatik doğrulama, listedeki null elemanları yakalamaz.
        if (request.Items.Any(i => i is null))
            return Problem("Kalem boş olamaz.", statusCode: StatusCodes.Status400BadRequest);

        return ToResponse(await reservations.CreateAsync(request.Items, ct), StatusCodes.Status201Created);
    }

    [HttpPost("{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id, CancellationToken ct) =>
        ToResponse(await reservations.ConfirmAsync(id, ct), StatusCodes.Status200OK);

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct) =>
        ToResponse(await reservations.CancelAsync(id, ct), StatusCodes.Status200OK);

    private ObjectResult ToResponse(ReservationResult result, int successCode) => result.Outcome switch
    {
        ReservationOutcome.Success =>
            StatusCode(successCode, new ReservationResponse(result.Id, result.Status.ToString())),
        ReservationOutcome.NotFound => Problem(result.Error, statusCode: StatusCodes.Status404NotFound),
        _ => Problem(result.Error, statusCode: StatusCodes.Status409Conflict)
    };
}
