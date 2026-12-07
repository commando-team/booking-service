using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using API.Options;
using API.Services;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace API.Tests.Unit;

[TestFixture]
public sealed class SecurityServicesTests
{
    [Test]
    public void JwtService_GeneratesSignedTokenWithConfiguredIdentityAndExpiry()
    {
        const string key = "unit-test-signing-key-that-is-at-least-32-characters";
        const string issuer = "booking-service-tests";
        const string audience = "booking-service-test-client";
        const int expiryMinutes = 15;
        var userId = Guid.NewGuid();
        var service = new JwtService(Microsoft.Extensions.Options.Options.Create(new JwtOptions
        {
            Key = key,
            Issuer = issuer,
            Audience = audience,
            ExpiryMinutes = expiryMinutes
        }));

        var token = service.GenerateToken(userId);
        var handler = new JwtSecurityTokenHandler();
        var parsed = handler.ReadJwtToken(token);

        Assert.That(parsed.Issuer, Is.EqualTo(issuer));
        Assert.That(parsed.Audiences, Does.Contain(audience));
        Assert.That(parsed.Claims.Single(x => x.Type == JwtRegisteredClaimNames.Sub).Value, Is.EqualTo(userId.ToString()));
        Assert.That(parsed.ValidTo, Is.GreaterThan(DateTime.UtcNow));
        Assert.That(parsed.ValidTo, Is.LessThanOrEqualTo(DateTime.UtcNow.AddMinutes(expiryMinutes + 1)));

        var principal = handler.ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        }, out _);

        Assert.That(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, Is.EqualTo(userId.ToString()));
    }

    [Test]
    public void PasswordHasher_HashCanBeVerifiedAndDoesNotStorePlainText()
    {
        const string password = "correct horse battery staple";
        var hasher = new PasswordHasher();

        var hash = hasher.Hash(password);

        Assert.That(hash, Is.Not.EqualTo(password));
        Assert.That(hasher.Verify(password, hash), Is.True);
        Assert.That(hasher.Verify("wrong password", hash), Is.False);
    }
}
