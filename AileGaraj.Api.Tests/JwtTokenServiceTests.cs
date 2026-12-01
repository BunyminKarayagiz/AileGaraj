using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using AileGaraj.Api.Models;
using AileGaraj.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace AileGaraj.Api.Tests;

public class JwtTokenServiceTests
{
    [Fact]
    public async Task CreateTokenAsync_CreatesJwtWithUserAndRoleClaims()
    {
        var configuration = CreateConfiguration(accessTokenExpirationMinutes: "30");
        var userManager = CreateUserManager("Admin", "FamilyMember");
        var service = new JwtTokenService(configuration, userManager);
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(7);
        var user = new ApplicationUser
        {
            Id = "user-123",
            Email = "test@example.com",
            PhoneNumber = "5551234567",
            FirstName = "Test",
            LastName = "User"
        };
        var beforeCreate = DateTime.UtcNow;

        var response = await service.CreateTokenAsync(
            user,
            sessionId: 42,
            refreshToken: "refresh-token",
            refreshTokenExpiresAt: refreshTokenExpiresAt);

        Assert.NotEmpty(response.AccessToken);
        Assert.Equal("refresh-token", response.RefreshToken);
        Assert.Equal(refreshTokenExpiresAt, response.RefreshTokenExpiresAt);
        Assert.Equal("test@example.com", response.User.Email);
        Assert.Equal(new[] { "Admin", "FamilyMember" }, response.User.Roles);
        Assert.True(response.ExpiresAt >= beforeCreate.AddMinutes(30));
        Assert.True(response.ExpiresAt <= DateTime.UtcNow.AddMinutes(30));

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);

        Assert.Equal("AileGaraj.Tests", jwt.Issuer);
        Assert.Contains("AileGaraj.Tests", jwt.Audiences);
        Assert.Contains(jwt.Claims, claim =>
            claim.Type == JwtRegisteredClaimNames.Sub && claim.Value == "user-123");
        Assert.Contains(jwt.Claims, claim =>
            claim.Type == "sid" && claim.Value == "42");
        Assert.Equal(
            new[] { "Admin", "FamilyMember" },
            jwt.Claims
                .Where(claim => claim.Type == ClaimTypes.Role)
                .Select(claim => claim.Value));
        Assert.True(jwt.ValidTo > DateTime.UtcNow);
    }

    [Fact]
    public async Task CreateTokenAsync_UserWithNoRoles_ReturnsEmptyRoleList()
    {
        var configuration = CreateConfiguration(accessTokenExpirationMinutes: "30");
        var userManager = CreateUserManager();
        var service = new JwtTokenService(configuration, userManager);
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(7);
        var user = new ApplicationUser
        {
            Id = "user-without-role",
            Email = "norole@example.com",
            FirstName = "No",
            LastName = "Role"
        };

        var response = await service.CreateTokenAsync(
            user,
            sessionId: 7,
            refreshToken: "refresh-token",
            refreshTokenExpiresAt: refreshTokenExpiresAt);

        Assert.Empty(response.User.Roles);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);

        Assert.DoesNotContain(jwt.Claims, claim =>
            claim.Type == ClaimTypes.Role);
    }

    [Fact]
    public async Task CreateTokenAsync_ExpirationMinutesMissing_UsesFifteenMinutes()
    {
        var configuration = CreateConfiguration(accessTokenExpirationMinutes: null);
        var userManager = CreateUserManager();
        var service = new JwtTokenService(configuration, userManager);
        var beforeCreate = DateTime.UtcNow;
        var user = new ApplicationUser
        {
            Id = "expiration-user",
            Email = "expiration@example.com",
            FirstName = "Expires",
            LastName = "Soon"
        };

        var response = await service.CreateTokenAsync(
            user,
            sessionId: 1,
            refreshToken: "refresh-token",
            refreshTokenExpiresAt: DateTime.UtcNow.AddDays(1));
        var afterCreate = DateTime.UtcNow;

        Assert.True(response.ExpiresAt >= beforeCreate.AddMinutes(15));
        Assert.True(response.ExpiresAt <= afterCreate.AddMinutes(15));
    }

    private static IConfiguration CreateConfiguration(
        string? accessTokenExpirationMinutes)
    {
        var values = new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-secret-key-that-is-long-enough-for-hmac-sha256",
            ["Jwt:Issuer"] = "AileGaraj.Tests",
            ["Jwt:Audience"] = "AileGaraj.Tests"
        };

        if (accessTokenExpirationMinutes is not null)
        {
            values["Jwt:AccessTokenExpirationMinutes"] =
                accessTokenExpirationMinutes;
        }

        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }

    private static UserManager<ApplicationUser> CreateUserManager(
        params string[] roles)
    {
        var roleStore = new Mock<IUserRoleStore<ApplicationUser>>();
        roleStore
            .Setup(store => store.GetRolesAsync(
                It.IsAny<ApplicationUser>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(roles.ToList());

        return new UserManager<ApplicationUser>(
            roleStore.Object,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Mock.Of<IServiceProvider>(),
            Mock.Of<ILogger<UserManager<ApplicationUser>>>());
    }
}
