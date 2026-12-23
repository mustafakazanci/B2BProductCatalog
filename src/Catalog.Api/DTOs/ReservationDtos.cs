using System.ComponentModel.DataAnnotations;

namespace Catalog.Api.DTOs;

public record CreateReservationRequest([MinLength(1)] List<ReservationItemRequest> Items);
public record ReservationItemRequest([StringLength(40)] string Sku, [Range(1, int.MaxValue)] int Quantity);
public record ReservationResponse(Guid Id, string Status);
public record StockResponse(int OnHand, int Reserved, int Available);
