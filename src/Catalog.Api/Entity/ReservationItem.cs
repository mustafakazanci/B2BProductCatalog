namespace Catalog.Api.Entity;

public class ReservationItem
{
    public Guid ReservationId { get; set; }
    public required string Sku { get; set; }
    public int Quantity { get; set; }
}
