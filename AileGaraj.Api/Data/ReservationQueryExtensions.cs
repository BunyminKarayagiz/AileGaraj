using AileGaraj.Api.Models;

namespace AileGaraj.Api.Data;

public static class ReservationQueryExtensions
{
    public static IQueryable<Reservation> Overlapping(
        this IQueryable<Reservation> reservations,
        int vehicleId,
        DateTime startDate,
        DateTime endDate,
        int? excludingReservationId = null)
    {
        var overlapping = reservations.Where(reservation =>
            reservation.VehicleId == vehicleId &&
            reservation.Status == ReservationStatus.Reserved &&
            startDate < reservation.EndDate &&
            endDate > reservation.StartDate);

        return excludingReservationId.HasValue
            ? overlapping.Where(reservation =>
                reservation.Id != excludingReservationId.Value)
            : overlapping;
    }
}
