
using AileGaraj.Api.Authorization;
using AileGaraj.Api.Data;
using AileGaraj.Api.DTOs.Reservations;
using AileGaraj.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AileGaraj.Api.Filters;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Security.Claims;
using AileGaraj.Api.Services;

namespace AileGaraj.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
[ServiceFilter(typeof(RequireFamilyMembershipFilter))]
public class ReservationsController : FamilyBaseController
{
    private readonly ApplicationDbContext _context;
    private readonly IFamilyAuthorizationService _familyAuthorizationService;
    private readonly INotificationService _notificationService;

    public ReservationsController(
        ApplicationDbContext context,
        IFamilyAuthorizationService familyAuthorizationService,
        INotificationService notificationService)
    {
        _context = context;
        _familyAuthorizationService = familyAuthorizationService;
        _notificationService = notificationService;
    }

    // GET: api/reservations
    [HttpGet]
    public async Task<IActionResult> GetReservations()
    {
        // Görüntüleme izinleri: kendi ve başkalarının rezervasyonları ayrı
        // ayrı kontrol edilir (ExpensesController ile aynı yaklaşım).
        var canViewOwn = await _familyAuthorizationService
            .HasPermissionAsync(User, PermissionCodes.ReservationViewOwn);

        var canViewOthers = await _familyAuthorizationService
            .HasPermissionAsync(User, PermissionCodes.ReservationViewOthers);

        if (!canViewOwn && !canViewOthers)
            return Forbid();

        var currentMemberId = CurrentMembership.Id;

        var reservations = await _context.Reservations
            .Where(x => x.Vehicle.FamilyId == CurrentMembership.FamilyId)
            .Where(x =>
                (canViewOwn && x.FamilyMemberId == currentMemberId) ||
                (canViewOthers && x.FamilyMemberId != currentMemberId))
            .OrderByDescending(x => x.StartDate)
            .Select(x => new ReservationResponse
            {
                Id = x.Id,

                VehicleId = x.VehicleId,
                VehicleBrand = x.Vehicle.Brand,
                VehicleModel = x.Vehicle.Model,
                PlateNumber = x.Vehicle.PlateNumber,

                FamilyMemberId = x.FamilyMemberId,
                MemberName = x.FamilyMember.FirstNameSnapshot
                    + " " + x.FamilyMember.LastNameSnapshot,

                StartDate = x.StartDate,
                EndDate = x.EndDate,

                Destination = x.Destination,
                Description = x.Description,

                Status = x.Status,

                CreatedAt = x.CreatedAt,
                CompletedAt = x.CompletedAt,
                CancelledAt = x.CancelledAt,

                CancelledByFamilyMemberId = x.CancelledByFamilyMemberId,

                CancelledByName = x.CancelledByFamilyMember == null
                    ? null
                    : x.CancelledByFamilyMember.FirstNameSnapshot
                        + " " + x.CancelledByFamilyMember.LastNameSnapshot
            })
            .ToListAsync();

        foreach (var reservation in reservations)
        {
            reservation.StartDate = DateTime.SpecifyKind(
                reservation.StartDate, DateTimeKind.Utc);

            reservation.EndDate = DateTime.SpecifyKind(
                reservation.EndDate, DateTimeKind.Utc);

            reservation.CreatedAt = DateTime.SpecifyKind(
                reservation.CreatedAt, DateTimeKind.Utc);

            if (reservation.CompletedAt.HasValue)
            {
                reservation.CompletedAt = DateTime.SpecifyKind(
                    reservation.CompletedAt.Value, DateTimeKind.Utc);
            }

            if (reservation.CancelledAt.HasValue)
            {
                reservation.CancelledAt = DateTime.SpecifyKind(
                    reservation.CancelledAt.Value, DateTimeKind.Utc);
            }
        }

        return Ok(reservations);
    }

    // POST: api/reservations
    [HttpPost]
    [FamilyPermission(PermissionCodes.ReservationCreate)]
    public async Task<IActionResult> CreateReservation(
        CreateReservationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.EndDate <= request.StartDate)
            return BadRequest(new
            {
                message = "Bitiş tarihi başlangıç tarihinden Önce Olamaz."
            });

        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(x =>
            x.Id == request.VehicleId &&
            x.FamilyId == CurrentMembership.FamilyId &&
            x.IsActive);

        if (vehicle == null)
            return NotFound(new { message = "Aktif araç bulunamadı." });

        // Çakışma kontrolü ile kayıt arasında aynı araç için başka bir istek
        // araya girmesin diye araç bazlı kilit alınır. Kilit, transaction
        // sonlanınca (commit veya rollback) otomatik bırakılır.
        await using var transaction =
            await _context.Database.BeginTransactionAsync(cancellationToken);

        if (!await TryAcquireVehicleLockAsync(vehicle.Id, cancellationToken))
            return Conflict(new { message = LockBusyMessage });

        var hasConflict = await _context.Reservations
            .Overlapping(
                request.VehicleId,
                request.StartDate,
                request.EndDate)
            .AnyAsync(cancellationToken);

        if (hasConflict)
            return BadRequest(new
            {
                message = "Seçilen araç bu tarih aralığında başka bir rezervasyona sahip."
            });

        var reservation = new Reservation
        {
            VehicleId = vehicle.Id,
            FamilyMemberId = CurrentMembership.Id,

            StartDate = request.StartDate,
            EndDate = request.EndDate,

            Destination = request.Destination.Trim(),
            Description = request.Description?.Trim(),

            Status = ReservationStatus.Reserved,
            CreatedAt = DateTime.UtcNow
        };

        _context.Reservations.Add(reservation);

        await _context.SaveChangesAsync(cancellationToken);

        await _notificationService.QueueForFamilyAsync(
            CurrentMembership.FamilyId,
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            NotificationTypes.ReservationCreated,
            "Yeni rezervasyon",
            $"{vehicle.Brand} {vehicle.Model} için {reservation.Destination} rezervasyonu oluşturuldu.",
            "Reservation",
            reservation.Id,
            cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Ok(new
        {
            message = "Rezervasyon başarıyla oluşturuldu.",
            id = reservation.Id
        });
    }


    // PUT: api/reservations/{id}
    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateReservation(
        int id,
        UpdateReservationRequest request,
        CancellationToken cancellationToken = default)
    {
        var reservation = await _context.Reservations
            .Include(x => x.Vehicle)
            .FirstOrDefaultAsync(x =>
                x.Id == id &&
                x.Vehicle.FamilyId == CurrentMembership.FamilyId,
                cancellationToken);

        if (reservation == null)
            return NotFound(new
            {
                message = "Rezervasyon bulunamadı."
            });

        // Yalnızca aktif rezervasyonlar düzenlenebilir.
        if (reservation.Status != ReservationStatus.Reserved)
            return BadRequest(new
            {
                message = "Yalnızca aktif rezervasyonlar düzenlenebilir."
            });

        // Kullanıcının kendi rezervasyonu mu?
        bool isOwnReservation =
            reservation.FamilyMemberId == CurrentMembership.Id;

        bool hasPermission;

        if (isOwnReservation)
        {
            // Kendi rezervasyonunu düzenleme izni.
            hasPermission = await _familyAuthorizationService
                .HasPermissionAsync(User, PermissionCodes.ReservationEditOwn);
        }
        else
        {
            hasPermission = await _familyAuthorizationService
                .HasPermissionAsync(
                    User,
                    PermissionCodes.ReservationEditOthers);
        }

        if (!hasPermission)
            return Forbid();

        // Tarih kontrolü.
        if (request.EndDate <= request.StartDate)
            return BadRequest(new
            {
                message = "Bitiş tarihi başlangıç tarihinden sonra olmalıdır."
            });

        // Çakışma kontrolü ile kayıt arasında başka bir istek araya girmesin
        // diye araç bazlı kilit alınır (bkz. CreateReservation).
        await using var transaction =
            await _context.Database.BeginTransactionAsync(cancellationToken);

        if (!await TryAcquireVehicleLockAsync(
                reservation.VehicleId,
                cancellationToken))
            return Conflict(new { message = LockBusyMessage });

        // Kilidi beklerken rezervasyon iptal edilmiş veya tamamlanmış olabilir.
        await _context.Entry(reservation).ReloadAsync(cancellationToken);

        if (reservation.Status != ReservationStatus.Reserved)
            return BadRequest(new
            {
                message = "Yalnızca aktif rezervasyonlar düzenlenebilir."
            });

        // Aynı araç için başka bir rezervasyonla çakışma kontrolü.
        var hasConflict = await _context.Reservations
            .Overlapping(
                reservation.VehicleId,
                request.StartDate,
                request.EndDate,
                excludingReservationId: id)
            .AnyAsync(cancellationToken);

        if (hasConflict)
            return BadRequest(new
            {
                message = "Seçilen tarih aralığında başka bir rezervasyon bulunmaktadır."
            });

        reservation.StartDate = request.StartDate;
        reservation.EndDate = request.EndDate;
        reservation.Destination = request.Destination.Trim();
        reservation.Description = request.Description?.Trim();

        await _notificationService.QueueForFamilyAsync(
            CurrentMembership.FamilyId,
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            NotificationTypes.ReservationUpdated,
            "Rezervasyon güncellendi",
            $"{reservation.Vehicle.Brand} {reservation.Vehicle.Model} rezervasyonunun bilgileri güncellendi.",
            "Reservation",
            reservation.Id,
            cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Ok(new
        {
            message = "Rezervasyon başarıyla güncellendi."
        });
    }


    // DELETE: api/reservations/{id}
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> CancelReservation(
        int id,
        CancellationToken cancellationToken = default)
    {
        // Rezervasyonu yalnızca kullanıcının kendi ailesinden getir.
        var reservation = await _context.Reservations
            .Include(x => x.Vehicle)
            .FirstOrDefaultAsync(x =>
                x.Id == id &&
                x.Vehicle.FamilyId == CurrentMembership.FamilyId,
                cancellationToken);

        if (reservation == null)
            return NotFound(new
            {
                message = "Rezervasyon bulunamadı."
            });

        // Yalnızca aktif rezervasyonlar iptal edilebilir.
        if (reservation.Status != ReservationStatus.Reserved)
            return BadRequest(new
            {
                message = "Yalnızca aktif rezervasyonlar iptal edilebilir."
            });

        // Kullanıcının kendi rezervasyonu mu?
        bool isOwnReservation =
            reservation.FamilyMemberId == CurrentMembership.Id;

        bool hasPermission;

        if (isOwnReservation)
        {
            // Kendi rezervasyonunu iptal etme izni.
            hasPermission = await _familyAuthorizationService
                .HasPermissionAsync(
                    User,
                    PermissionCodes.ReservationCancelOwn);
        }
        else
        {
            // Başkasının rezervasyonunu yalnızca yöneticiler iptal edebilir.
            hasPermission =
                CurrentMembership.Role == FamilyRoles.Admin ||
                User.IsInRole("SuperAdmin");
        }

        if (!hasPermission)
            return Forbid();

        // İptal bilgilerini güncelle.
        reservation.Status = ReservationStatus.Cancelled;
        reservation.CancelledAt = DateTime.UtcNow;
        reservation.CancelledByFamilyMemberId = CurrentMembership.Id;

        await _notificationService.QueueForFamilyAsync(
            CurrentMembership.FamilyId,
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            NotificationTypes.ReservationCancelled,
            "Rezervasyon iptal edildi",
            $"{reservation.Vehicle.Brand} {reservation.Vehicle.Model} rezervasyonu iptal edildi.",
            "Reservation",
            reservation.Id,
            cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new
        {
            message = "Rezervasyon başarıyla iptal edildi."
        });
    }

    private const string LockBusyMessage =
        "Bu araç için başka bir rezervasyon işlemi sürüyor. Lütfen tekrar deneyin.";

    // Aynı araç için rezervasyon oluşturma/düzenleme işlemlerini sıraya sokar.
    // Mutlaka açık bir transaction içinde çağrılmalıdır; kilit transaction
    // bitince otomatik bırakılır. SQL Server'da zaman aralığı için
    // "exclusion constraint" olmadığından çakışmayı veritabanı garanti edemez,
    // bu yüzden uygulama katmanında kilit kullanılır.
    private async Task<bool> TryAcquireVehicleLockAsync(
        int vehicleId,
        CancellationToken cancellationToken)
    {
        var result = new SqlParameter("@result", SqlDbType.Int)
        {
            Direction = ParameterDirection.Output
        };

        var resource = new SqlParameter(
            "@resource",
            $"AileGaraj:reservation:vehicle:{vehicleId}");

        await _context.Database.ExecuteSqlRawAsync(
            "EXEC @result = sp_getapplock " +
            "@Resource = @resource, " +
            "@LockMode = 'Exclusive', " +
            "@LockOwner = 'Transaction', " +
            "@LockTimeout = 5000;",
            new object[] { result, resource },
            cancellationToken);

        // 0 ve 1: kilit alındı. Negatif değerler: zaman aşımı, deadlock vb.
        return result.Value is int code && code >= 0;
    }
}
