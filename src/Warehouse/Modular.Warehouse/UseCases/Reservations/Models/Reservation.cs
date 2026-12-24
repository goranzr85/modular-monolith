using JasperFx;
using Modular.Warehouse.SourceModels;

namespace Modular.Warehouse.UseCases.Reservations.Models;

public sealed class Reservation
{
    [Identity]
    public string Id { get; set; } = string.Empty;
    public ReservationStatus Status { get; set; }
    public ReservedItem[] Items { get; set; } = [];

    public static string StreamKey(Guid orderId) => orderId.ToString();

    public void Apply(ReservationMade reservationMade)
    {
        Id = StreamKey(reservationMade.OrderId);
        Status = ReservationStatus.Active;
        Items = reservationMade.Items;
    }

    public void Apply(ReservationRejected reservationRejected)
    {
        Id = StreamKey(reservationRejected.OrderId);
        Status = ReservationStatus.Rejected;
    }

    public void Apply(ReservationClosed reservationClosed)
    {
        Id = StreamKey(reservationClosed.OrderId);
        Status = ReservationStatus.Closed;
    }
}

public enum ReservationStatus
{
    Active,
    Rejected,
    Closed
}
