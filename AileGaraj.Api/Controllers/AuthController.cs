
using AileGaraj.Api.DTOs.Auth;
using AileGaraj.Api.Models;
using AileGaraj.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using AileGaraj.Api.Services.Verification.Interfaces;
using AileGaraj.Api.Services.Verification.Requests;
using Microsoft.AspNetCore.RateLimiting;

namespace AileGaraj.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly SessionService _sessionService;
    private readonly IUserVerificationService _verificationService;
    private readonly IEmailSender _emailSender;
    private readonly IConfiguration _configuration;

    public sealed class ForgotPasswordRequest
    {
        public string Email { get; set; } = string.Empty;
    }

    public sealed class ResetPasswordRequest
    {
        public string UserId { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public string NewPassword { get; set; } = string.Empty;
    }

    public AuthController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        SessionService sessionService,
        IUserVerificationService verificationService,
        IEmailSender emailSender,
        IConfiguration configuration)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _sessionService = sessionService;
        _verificationService = verificationService;
        _emailSender = emailSender;
        _configuration = configuration;
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var existingUser = await _userManager.FindByEmailAsync(email);

        if (existingUser != null)
            return BadRequest(new { message = "Bu e-posta adresi zaten kullanılıyor." });

        var userName = await GenerateUserNameAsync(
            request.FirstName,
            request.LastName
        );

        var user = new ApplicationUser
        {
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Email = email,
            UserName = userName,
            PhoneNumber = request.PhoneNumber.Trim(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var result = await _userManager.CreateAsync(user, request.Password);

        if (!result.Succeeded)
            return BadRequest(new
            {
                errors = result.Errors.Select(x => x.Description)
            });

        await _verificationService.SendAsync(
            new EmailVerificationRequest
            {
                UserId = user.Id,
                Email = user.Email ?? string.Empty
            }
        );

        return Ok(new
        {
            message = "Hesabınız oluşturuldu. Devam etmek için e-posta adresinizi doğrulayın."
        });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await _userManager.FindByEmailAsync(email);

        if (user == null || !user.IsActive)
            return Unauthorized(new { message = "E-posta veya şifre hatalı." });

        if (!user.EmailConfirmed)
            return Unauthorized(new
            {
                message = "Giriş yapmadan önce e-posta adresinizi doğrulayın.",
                code = "EMAIL_NOT_CONFIRMED"
            });

        var result = await _signInManager.CheckPasswordSignInAsync(
            user,
            request.Password,
            lockoutOnFailure: true
        );

        if (result.IsLockedOut)
            return StatusCode(423, new
            {
                message = "Çok fazla başarısız giriş denemesi. 5 dakika sonra tekrar deneyin."
            });

        if (!result.Succeeded)
            return Unauthorized(new { message = "E-posta veya şifre hatalı." });

        var response = await _sessionService.CreateSessionAsync(
            user,
            Request.Headers.UserAgent.ToString()
        );

        return Ok(response);
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshTokenRequest request)
    {
        var response = await _sessionService.RefreshSessionAsync(
            request.RefreshToken
        );

        if (response == null)
            return Unauthorized(new
            {
                message = "Oturum geçersiz veya süresi dolmuş."
            });

        return Ok(response);
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var sessionClaim = User.FindFirst("sid")?.Value;

        if (!int.TryParse(sessionClaim, out var sessionId))
            return Unauthorized();

        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        await _sessionService.RevokeSessionAsync(sessionId, userId);

        return Ok(new { message = "Oturum başarıyla kapatıldı." });
    }

    private async Task<string> GenerateUserNameAsync(
        string firstName,
        string lastName)
    {
        var userName = $"{firstName.Trim()}.{lastName.Trim()}"
            .ToLowerInvariant();

        userName = userName
            .Replace("ı", "i")
            .Replace("ğ", "g")
            .Replace("ü", "u")
            .Replace("ş", "s")
            .Replace("ö", "o")
            .Replace("ç", "c");

        var baseUserName = userName;
        var counter = 1;

        while (await _userManager.FindByNameAsync(userName) != null)
        {
            userName = $"{baseUserName}{counter}";
            counter++;
        }

        return userName;
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request)
    {
        var normalizedEmail = request.Email?.Trim();

        if (!string.IsNullOrEmpty(normalizedEmail))
        {
            var user = await _userManager.FindByEmailAsync(normalizedEmail);

            if (user is not null && user.IsActive)
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var frontendBaseUrl = _configuration["Frontend:BaseUrl"]
                    ?? "http://localhost:5173";
                var resetUrl =
                    $"{frontendBaseUrl.TrimEnd('/')}/reset-password" +
                    $"?userId={Uri.EscapeDataString(user.Id)}" +
                    $"&token={Uri.EscapeDataString(token)}";

                await _emailSender.SendAsync(
                    user.Email!,
                    "AileGaraj - Şifre Sıfırlama",
                    $"""
                    <div style="font-family:Arial,sans-serif;padding:24px;color:#240046;">
                        <h2>Şifre sıfırlama isteği</h2>
                        <p>AileGaraj hesabınız için şifre sıfırlama bağlantısı oluşturuldu.</p>
                        <p><a href="{resetUrl}" style="display:inline-block;padding:12px 18px;background:#5A189A;color:#fff;text-decoration:none;border-radius:10px;">Şifremi Sıfırla</a></p>
                        <p style="color:#64748b;font-size:13px;">Bu isteği siz yapmadıysanız bu e-postayı dikkate almayın.</p>
                    </div>
                    """);
            }
        }

        return Ok(new
        {
            message = "Eğer bu e-posta adresine bağlı aktif bir hesap varsa şifre sıfırlama bağlantısı gönderildi."
        });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.UserId) ||
            string.IsNullOrWhiteSpace(request.Token))
            return BadRequest(new { message = "Sıfırlama bilgileri eksik." });

        var user = await _userManager.FindByIdAsync(request.UserId);
        if (user is null || !user.IsActive)
            return BadRequest(new { message = "Şifre sıfırlama isteği geçersiz." });

        var result = await _userManager.ResetPasswordAsync(
            user,
            request.Token,
            request.NewPassword);

        if (!result.Succeeded)
            return BadRequest(new
            {
                message = "Şifre sıfırlanamadı.",
                errors = result.Errors.Select(x => x.Description)
            });

        await _userManager.UpdateSecurityStampAsync(user);
        await _sessionService.RevokeAllSessionsAsync(user.Id);

        return Ok(new
        {
            message = "Şifreniz güncellendi. Yeni şifrenizle giriş yapabilirsiniz."
        });
    }

    [HttpPost("verify-email")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyEmail(
    [FromBody] VerifyEmailRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.UserId) ||
            string.IsNullOrWhiteSpace(request.Token))
        {
            return BadRequest(new
            {
                message = "Doğrulama bilgileri eksik."
            });
        }

        var result = await _verificationService.VerifyAsync(
            new EmailVerificationRequest
            {
                UserId = request.UserId
            },
            request.Token
        );

        if (!result)
        {
            return BadRequest(new
            {
                message = "Doğrulama bağlantısı geçersiz veya süresi dolmuş."
            });
        }

        return Ok(new
        {
            message = "E-posta adresiniz başarıyla doğrulandı."
        });
    }

    [HttpPost("resend-verification")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResendVerification(
    [FromBody] ResendVerificationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return BadRequest(new
            {
                message = "E-posta adresi gereklidir."
            });
        }

        var normalizedEmail = request.Email.Trim();

        var user = await _userManager.FindByEmailAsync(normalizedEmail);

        // Hesap varlığını dışarıya belli etmiyoruz.
        if (user is not null && !user.EmailConfirmed && user.IsActive)
        {
            await _verificationService.SendAsync(
                new EmailVerificationRequest
                {
                    UserId = user.Id,
                    Email = user.Email ?? string.Empty
                }
            );
        }

        return Ok(new
        {
            message = "Eğer bu adres doğrulanmamış bir hesaba aitse doğrulama e-postası gönderildi."
        });
    }
}
