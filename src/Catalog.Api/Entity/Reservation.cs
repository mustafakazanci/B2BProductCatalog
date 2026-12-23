namespace Catalog.Api.Entity;

public enum ReservationStatus { Pending, Confirmed, Cancelled }

public class Reservation
{
    public Guid Id { get; set; }
    public ReservationStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<ReservationItem> Items { get; set; } = [];
}
