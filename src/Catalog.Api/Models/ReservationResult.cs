using Catalog.Api.Entity;

namespace Catalog.Api.Models;

public enum ReservationOutcome { Success, NotFound, Conflict }

public record ReservationResult(
    ReservationOutcome Outcome, Guid Id = default, ReservationStatus Status = default, string? Error = null);
