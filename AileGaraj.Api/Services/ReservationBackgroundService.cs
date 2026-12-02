
using AileGaraj.Api.Data;
using AileGaraj.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace AileGaraj.Api.Services;

public class ReservationBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReservationBackgroundService> _logger;

    public ReservationBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<ReservationBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromMinutes(1));

        do
        {
            try
            {
                await CreateUpcomingReservationRemindersAsync(stoppingToken);
                await CompleteExpiredReservationsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Rezervasyon arka plan işleri yürütülürken hata oluştu.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CreateUpcomingReservationRemindersAsync(
        CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();
        var notificationService = scope.ServiceProvider
            .GetRequiredService<INotificationService>();

        var now = DateTime.UtcNow;
        var reminderWindowEnd = now.AddHours(1);
        var upcomingReservations = await context.Reservations
            .Where(x =>
                x.Status == ReservationStatus.Reserved &&
                x.StartDate > now &&
                x.StartDate <= reminderWindowEnd)
            .Select(x => new
            {
                x.Id,
                x.StartDate,
                x.FamilyMember.UserId,
                x.Vehicle.Brand,
                x.Vehicle.Model
            })
            .ToListAsync(stoppingToken);

        foreach (var reservation in upcomingReservations)
        {
            await notificationService.QueueUniqueForUserAsync(
                reservation.UserId,
                NotificationTypes.ReservationReminder,
                "Yaklaşan rezervasyon",
                $"{reservation.Brand} {reservation.Model} araç rezervasyonun bir saat içinde başlayacak.",
                "Reservation",
                reservation.Id,
                $"reservation-reminder:{reservation.Id}:{reservation.StartDate.Ticks}",
                stoppingToken);
        }

        if (context.ChangeTracker.HasChanges())
            await context.SaveChangesAsync(stoppingToken);
    }

    private async Task CompleteExpiredReservationsAsync(
        CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var now = DateTime.UtcNow;

        var affectedRows = await context.Reservations
            .Where(x =>
                x.Status == ReservationStatus.Reserved &&
                x.EndDate <= now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    x => x.Status,
                    ReservationStatus.Completed)
                .SetProperty(
                    x => x.CompletedAt,
                    now),
                stoppingToken);

        if (affectedRows > 0)
        {
            _logger.LogInformation(
                "{Count} rezervasyon otomatik olarak tamamlandı.",
                affectedRows);
        }
    }
}
