
using AileGaraj.Api.Data;
using AileGaraj.Api.DTOs.Families;
using AileGaraj.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using AileGaraj.Api.Services.Verification.Interfaces;
using AileGaraj.Api.Services;


namespace AileGaraj.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class FamiliesController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IUserVerificationService _verificationService;
    private readonly INotificationService _notificationService;

    public FamiliesController(ApplicationDbContext context,
         IUserVerificationService verificationService,
         INotificationService notificationService)
    {
        _context = context;
        _verificationService = verificationService;
        _notificationService = notificationService;
    }

    [HttpPost]
    public async Task<IActionResult> CreateFamily(CreateFamilyRequest request)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        // Kullanıcının zaten aktif bir ailesi var mı?
        var existingMembership = await _context.FamilyMembers
            .AnyAsync(x => x.UserId == userId && x.IsActive);

        if (existingMembership)
            return BadRequest(new
            {
                message = "Zaten aktif bir aile üyeliğiniz bulunuyor."
            });

        var user = await _context.Users
            .FirstOrDefaultAsync(x => x.Id == userId && x.IsActive);

        if (user == null)
            return Unauthorized();

        var now = DateTime.UtcNow;

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        var family = new Family
        {
            Name = request.Name.Trim(),
            CreatedByUserId = userId,
            CreatedAt = now,
            IsActive = true
        };

        var isVerified = await _verificationService.IsUserVerifiedAsync(userId);

        if (!isVerified)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Aile oluşturabilmek için önce e-posta adresinizi doğrulamanız gerekiyor."
            });
        }

        _context.Families.Add(family);

        await _context.SaveChangesAsync();

        var familyMember = new FamilyMember
        {
            FamilyId = family.Id,
            UserId = userId,
            Role = FamilyRoles.Admin,
            JoinedAt = now,
            IsActive = true,
            FirstNameSnapshot = user.FirstName,
            LastNameSnapshot = user.LastName
        };

        _context.FamilyMembers.Add(familyMember);

        await _context.SaveChangesAsync();

        await transaction.CommitAsync();

        var response = new FamilyResponse
        {
            Id = family.Id,
            Name = family.Name,
            Role = familyMember.Role,
            CreatedAt = family.CreatedAt,
            MemberCount = 1
        };

        return Ok(response);
    }

    [HttpPost("{familyId:int}/invitations")]
    public async Task<IActionResult> CreateInvitation(int familyId)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var membership = await _context.FamilyMembers
            .Include(x => x.Family)
            .FirstOrDefaultAsync(x =>
                x.FamilyId == familyId &&
                x.UserId == userId &&
                x.IsActive &&
                x.Family.IsActive);

        if (membership == null)
            return NotFound(new { message = "Aktif aile üyeliği bulunamadı." });

        if (membership.Role != FamilyRoles.Admin)
            return Forbid();

        // 8 karakterlik, tahmin edilmesi zor davet kodu.
        const string characters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        string inviteCode;

        do
        {
            var randomBytes = RandomNumberGenerator.GetBytes(8);

            inviteCode = new string(randomBytes.Select(b =>
                characters[b % characters.Length]).ToArray());

        } while (await _context.FamilyInvitations
            .AnyAsync(x => x.InviteCode == inviteCode));

        var now = DateTime.UtcNow;

        var invitation = new FamilyInvitation
        {
            FamilyId = familyId,
            InviteCode = inviteCode,
            CreatedByUserId = userId,
            CreatedAt = now,
            ExpiresAt = now.AddHours(1),
            IsActive = true
        };

        _context.FamilyInvitations.Add(invitation);
        await _context.SaveChangesAsync();

        return Ok(new CreateInvitationResponse
        {
            InviteCode = inviteCode,
            CreatedAt = invitation.CreatedAt,
            ExpiresAt = invitation.ExpiresAt
        });
    }

    [HttpGet("my-family")]
    public async Task<IActionResult> GetMyFamily()
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var membership = await _context.FamilyMembers
            .Include(x => x.Family)
            .FirstOrDefaultAsync(x =>
                x.UserId == userId &&
                x.IsActive &&
                x.Family.IsActive);

        if (membership == null)
            return Ok(null);

        var memberCount = await _context.FamilyMembers
            .CountAsync(x =>
                x.FamilyId == membership.FamilyId &&
                x.IsActive);

        var response = new FamilyResponse
        {
            Id = membership.Family.Id,
            Name = membership.Family.Name,
            Role = membership.Role,
            CreatedAt = membership.Family.CreatedAt,
            MemberCount = memberCount
        };

        return Ok(response);
    }


    [HttpGet("my-permissions")]
    public async Task<IActionResult> GetMyPermissions()
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var membership = await _context.FamilyMembers
            .Include(x => x.Family)
            .FirstOrDefaultAsync(x =>
                x.UserId == userId &&
                x.IsActive &&
                x.Family.IsActive);

        if (membership == null)
            return NotFound(new
            {
                message = "Aktif aile üyeliğiniz bulunamadı."
            });

        var isAdmin =
            membership.Role == FamilyRoles.Admin ||
            User.IsInRole("SuperAdmin");

        var memberPermissions = await _context.FamilyMemberPermissions
            .Where(x => x.FamilyMemberId == membership.Id)
            .ToDictionaryAsync(
                x => x.PermissionCode,
                x => x.IsAllowed
            );

        var permissions = PermissionDefaults.Values
            .Select(permission => new
            {
                permissionCode = permission.Key,

                isAllowed = isAdmin ||
                    (memberPermissions.TryGetValue(
                        permission.Key,
                        out var customPermission)
                        ? customPermission
                        : permission.Value)
            })
            .ToList();

        return Ok(permissions);
    }


    [HttpPost("join")]
    public async Task<IActionResult> JoinFamily(JoinFamilyRequest request)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var inviteCode = request.InviteCode.Trim().ToUpperInvariant();
        var now = DateTime.UtcNow;

        var invitation = await _context.FamilyInvitations
            .Include(x => x.Family)
            .FirstOrDefaultAsync(x =>
                x.InviteCode == inviteCode &&
                x.IsActive &&
                x.ExpiresAt > now &&
                x.Family.IsActive);

        if (invitation == null)
            return BadRequest(new
            {
                message = "Davet kodu geçersiz veya süresi dolmuş."
            });

        // Kullanıcı daha önce bu kodu kullanmış mı?
        var alreadyUsed = await _context.FamilyInvitationUses
            .AnyAsync(x =>
                x.FamilyInvitationId == invitation.Id &&
                x.UserId == userId);

        if (alreadyUsed)
            return BadRequest(new
            {
                message = "Bu davet kodunu daha önce kullandınız."
            });

        // Kullanıcının başka aktif aile üyeliği var mı?
        var existingMembership = await _context.FamilyMembers
            .AnyAsync(x => x.UserId == userId && x.IsActive);

        if (existingMembership)
            return BadRequest(new
            {
                message = "Zaten aktif bir aile üyeliğiniz bulunuyor."
            });

        var user = await _context.Users
            .FirstOrDefaultAsync(x => x.Id == userId && x.IsActive);

        if (user == null)
            return Unauthorized();

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        var familyMember = new FamilyMember
        {
            FamilyId = invitation.FamilyId,
            UserId = userId,
            Role = FamilyRoles.Member,
            JoinedAt = now,
            IsActive = true,
            JoinedWithInvitationId = invitation.Id,
            FirstNameSnapshot = user.FirstName,
            LastNameSnapshot = user.LastName
        };

        var invitationUse = new FamilyInvitationUse
        {
            FamilyInvitationId = invitation.Id,
            UserId = userId,
            UsedAt = now
        };

        _context.FamilyMembers.Add(familyMember);
        _context.FamilyInvitationUses.Add(invitationUse);

        await _notificationService.QueueForFamilyAsync(
            invitation.FamilyId,
            userId,
            NotificationTypes.FamilyMemberJoined,
            "Aileye yeni üye katıldı",
            $"{user.FirstName} {user.LastName} aileye katıldı.",
            "Family",
            invitation.FamilyId,
            HttpContext.RequestAborted);

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        return Ok(new FamilyResponse
        {
            Id = invitation.FamilyId,
            Name = invitation.Family.Name,
            Role = FamilyRoles.Member,
            CreatedAt = invitation.Family.CreatedAt,
            MemberCount = await _context.FamilyMembers.CountAsync(x =>
                x.FamilyId == invitation.FamilyId && x.IsActive)
        });
    }

    [HttpPut("{familyId:int}")]
    public async Task<IActionResult> UpdateFamily(
    int familyId,
    UpdateFamilyRequest request)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        var membership = await _context.FamilyMembers
            .Include(x => x.Family)
            .FirstOrDefaultAsync(x =>
                x.FamilyId == familyId &&
                x.UserId == userId &&
                x.IsActive &&
                x.Family.IsActive);

        if (membership == null)
            return NotFound();

        if (membership.Role != FamilyRoles.Admin)
            return Forbid();

        var familyName = request.Name.Trim();
        var description = request.Description?.Trim();
        var familyChanged =
            membership.Family.Name != familyName ||
            membership.Family.Description != description;

        membership.Family.Name = familyName;
        membership.Family.Description = description;
        membership.Family.UpdatedAt = DateTime.UtcNow;

        if (familyChanged)
        {
            await _notificationService.QueueForFamilyAsync(
                familyId,
                userId,
                NotificationTypes.FamilyUpdated,
                "Aile bilgileri güncellendi",
                $"Aile bilgileri “{familyName}” olarak güncellendi.",
                "Family",
                familyId,
                HttpContext.RequestAborted);
        }

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Aile bilgileri güncellendi.",
            membership.Family.Name,
            membership.Family.Description
        });
    }

    [HttpGet("{familyId:int}/members")]
    public async Task<IActionResult> GetFamilyMembers(int familyId)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        var isMember = await _context.FamilyMembers
            .AnyAsync(x =>
                x.FamilyId == familyId &&
                x.UserId == userId &&
                x.IsActive &&
                x.Family.IsActive);

        if (!isMember)
            return Forbid();

        var members = await _context.FamilyMembers
            .Where(x => x.FamilyId == familyId && x.IsActive)
            .OrderBy(x => x.JoinedAt)
            .Select(x => new FamilyMemberResponse
            {
                Id = x.Id,
                FirstName = x.FirstNameSnapshot,
                LastName = x.LastNameSnapshot,
                Email = x.User.Email ?? string.Empty,
                PhoneNumber = x.User.PhoneNumber,
                Role = x.Role,
                JoinedAt = x.JoinedAt,
                IsCurrentUser = x.UserId == userId
            })
            .ToListAsync();

        return Ok(members);
    }

    [HttpPut("{familyId:int}/members/{memberId:int}/role")]
    public async Task<IActionResult> ChangeMemberRole(
    int familyId,
    int memberId,
    ChangeMemberRoleRequest request)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        var adminMembership = await _context.FamilyMembers
            .Include(x => x.Family)
            .FirstOrDefaultAsync(x =>
                x.FamilyId == familyId &&
                x.UserId == userId &&
                x.IsActive &&
                x.Family.IsActive);

        if (adminMembership == null)
            return NotFound();

        if (adminMembership.Role != FamilyRoles.Admin)
            return Forbid();

        if (request.Role != FamilyRoles.Admin &&
            request.Role != FamilyRoles.Member)
        {
            return BadRequest(new
            {
                message = "Geçersiz rol. FamilyAdmin veya FamilyMember kullanın."
            });
        }

        var targetMember = await _context.FamilyMembers
            .FirstOrDefaultAsync(x =>
                x.Id == memberId &&
                x.FamilyId == familyId &&
                x.IsActive);

        if (targetMember == null)
            return NotFound(new { message = "Üye bulunamadı." });

        // Son yöneticinin yöneticiliği kaldırılamaz.
        if (targetMember.Role == FamilyRoles.Admin &&
            request.Role == FamilyRoles.Member)
        {
            var adminCount = await _context.FamilyMembers.CountAsync(x =>
                x.FamilyId == familyId &&
                x.IsActive &&
                x.Role == FamilyRoles.Admin);

            if (adminCount <= 1)
                return BadRequest(new
                {
                    message = "Ailenin son yöneticisinin rolü değiştirilemez."
                });
        }

        if (targetMember.Role != request.Role)
        {
            targetMember.Role = request.Role;

            await _notificationService.QueueForUsersAsync(
                [targetMember.UserId],
                NotificationTypes.FamilyMemberRoleChanged,
                "Aile rolün güncellendi",
                $"Aile içindeki yeni rolün: {request.Role}.",
                "Family",
                familyId,
                HttpContext.RequestAborted);
        }

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Üye rolü güncellendi.",
            targetMember.Id,
            targetMember.Role
        });
    }

    [HttpDelete("{familyId:int}/members/{memberId:int}")]
    public async Task<IActionResult> RemoveMember(
    int familyId,
    int memberId)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        var adminMembership = await _context.FamilyMembers
            .Include(x => x.Family)
            .FirstOrDefaultAsync(x =>
                x.FamilyId == familyId &&
                x.UserId == userId &&
                x.IsActive &&
                x.Family.IsActive);

        if (adminMembership == null)
            return NotFound();

        if (adminMembership.Role != FamilyRoles.Admin)
            return Forbid();

        var targetMember = await _context.FamilyMembers
            .FirstOrDefaultAsync(x =>
                x.Id == memberId &&
                x.FamilyId == familyId &&
                x.IsActive);

        if (targetMember == null)
            return NotFound(new { message = "Üye bulunamadı." });

        // Yönetici kendisini bu endpoint üzerinden çıkaramaz.
        // Kendi ayrılma işlemi için leave endpoint'i kullanılacak.
        if (targetMember.UserId == userId)
            return BadRequest(new
            {
                message = "Kendinizi çıkarmak için aileden ayrılma işlemini kullanın."
            });

        if (targetMember.Role == FamilyRoles.Admin)
        {
            var adminCount = await _context.FamilyMembers.CountAsync(x =>
                x.FamilyId == familyId &&
                x.IsActive &&
                x.Role == FamilyRoles.Admin);

            if (adminCount <= 1)
                return BadRequest(new
                {
                    message = "Ailenin son yöneticisi aileden çıkarılamaz."
                });
        }

        targetMember.IsActive = false;
        targetMember.LeftAt = DateTime.UtcNow;

        await _notificationService.QueueForUsersAsync(
            [targetMember.UserId],
            NotificationTypes.FamilyMemberRemoved,
            "Aile üyeliğin sonlandırıldı",
            "Aile yöneticisi aile üyeliğini sonlandırdı.",
            "Family",
            familyId,
            HttpContext.RequestAborted);

        await _context.SaveChangesAsync();

        return Ok(new { message = "Üye aileden çıkarıldı." });
    }


    [HttpPost("{familyId:int}/leave")]
    public async Task<IActionResult> LeaveFamily(int familyId)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var membership = await _context.FamilyMembers
            .Include(x => x.Family)
            .FirstOrDefaultAsync(x =>
                x.FamilyId == familyId &&
                x.UserId == userId &&
                x.IsActive &&
                x.Family.IsActive);

        if (membership == null)
            return NotFound(new
            {
                message = "Aktif aile üyeliğiniz bulunamadı."
            });

        // Ailedeki diğer aktif üyeleri kontrol et.
        var otherActiveMemberCount = await _context.FamilyMembers
            .CountAsync(x =>
                x.FamilyId == familyId &&
                x.IsActive &&
                x.UserId != userId);

        // Başka üye varsa son yönetici ayrılamaz.
        if (membership.Role == FamilyRoles.Admin &&
            otherActiveMemberCount > 0)
        {
            var otherAdminExists = await _context.FamilyMembers
                .AnyAsync(x =>
                    x.FamilyId == familyId &&
                    x.IsActive &&
                    x.UserId != userId &&
                    x.Role == FamilyRoles.Admin);

            if (!otherAdminExists)
            {
                return BadRequest(new
                {
                    message = "Ailenin son yöneticisisiniz. Ayrılmadan önce başka bir üyeyi yönetici yapmalısınız."
                });
            }
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        var now = DateTime.UtcNow;

        membership.IsActive = false;
        membership.LeftAt = now;

        // Ailede başka aktif üye kalmadıysa aileyi de pasife al.
        if (otherActiveMemberCount == 0)
        {
            membership.Family.IsActive = false;
            membership.Family.UpdatedAt = now;
        }

        if (otherActiveMemberCount > 0)
        {
            await _notificationService.QueueForFamilyAsync(
                familyId,
                userId,
                NotificationTypes.FamilyMemberLeft,
                "Bir üye aileden ayrıldı",
                $"{membership.FirstNameSnapshot} {membership.LastNameSnapshot} aileden ayrıldı.",
                "Family",
                familyId,
                HttpContext.RequestAborted);
        }

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        return Ok(new
        {
            message = otherActiveMemberCount == 0
                ? "Aileden ayrıldınız. Başka aktif üye bulunmadığı için aile de kapatıldı."
                : "Aileden başarıyla ayrıldınız."
        });
    }

}
