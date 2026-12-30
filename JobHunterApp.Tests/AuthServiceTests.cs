using System;
using System.Security.Claims;
using JobHunterApp.Services.Auth;
using Xunit;

namespace JobHunterApp.Tests;

public class AuthServiceTests
{
    private const string StrongTestSecret = "UnitTest-SuperStrong-JwtSecret-Key-AtLeast-32-Chars-Long-2026!";

    [Fact]
    public void PasswordHashService_GeneratesUniqueSaltedHashesAndVerifiesCorrectly()
    {
        var hasher = new PasswordHashService();
        string hash1 = hasher.HashPassword("SenhaForte#2026!");
        string hash2 = hasher.HashPassword("SenhaForte#2026!");

        Assert.StartsWith("v1$100000$", hash1);
        Assert.NotEqual(hash1, hash2); // Salt aleatório garante hashes distintos para a mesma senha
        Assert.True(hasher.VerifyPassword("SenhaForte#2026!", hash1));
        Assert.True(hasher.VerifyPassword("SenhaForte#2026!", hash2));
        Assert.False(hasher.VerifyPassword("SenhaErrada#2026!", hash1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("plaintext")]
    [InlineData("v2$100000$abc$def")]
    [InlineData("v1$500$abc$def")] // Iterações abaixo do mínimo seguro
    [InlineData("v1$100000$not-base64!$also-invalid!")]
    public void PasswordHashService_RejectsMalformedOrWeakHashes(string malformedHash)
    {
        var hasher = new PasswordHashService();
        Assert.False(hasher.VerifyPassword("QualquerSenha", malformedHash));
    }

    [Fact]
    public void JwtTokenService_GeneratesAndValidatesSignedTokenWithClaims()
    {
        var options = new AuthOptions
        {
            Enabled = true,
            JwtSecret = StrongTestSecret,
            Issuer = "JobHunterAI",
            Audience = "JobHunterAI.Client",
            TokenExpirationHours = 8
        };

        var jwtService = new JwtTokenService(options);
        var tokenResult = jwtService.GenerateToken("admin", "Admin");

        Assert.False(string.IsNullOrWhiteSpace(tokenResult.AccessToken));
        Assert.True(tokenResult.ExpiresAtUtc > DateTime.UtcNow.AddHours(7));

        var principal = jwtService.ValidateToken(tokenResult.AccessToken);
        Assert.NotNull(principal);
        Assert.Equal("admin", principal!.Identity?.Name);
        Assert.Equal("Admin", principal.FindFirstValue(ClaimTypes.Role));
    }

    [Fact]
    public void JwtTokenService_RejectsTamperedTokenOrWrongSecret()
    {
        var optionsA = new AuthOptions { Enabled = true, JwtSecret = StrongTestSecret };
        var optionsB = new AuthOptions { Enabled = true, JwtSecret = "Another-Completely-Different-Secret-Key-32-Chars-Long!!" };

        var serviceA = new JwtTokenService(optionsA);
        var serviceB = new JwtTokenService(optionsB);

        string token = serviceA.GenerateToken("admin").AccessToken;

        Assert.Null(serviceB.ValidateToken(token));
        Assert.Null(serviceA.ValidateToken(token + "tampered"));
    }

    [Fact]
    public void AuthService_AuthenticatesValidCredentialsAndRejectsInvalidOnes()
    {
        var hasher = new PasswordHashService();
        string hash = hasher.HashPassword("SuperSegura#99");
        var options = new AuthOptions
        {
            Enabled = true,
            JwtSecret = StrongTestSecret,
            AdminUsername = "bruno",
            AdminPasswordHash = hash
        };

        var jwtService = new JwtTokenService(options);
        var authService = new AuthService(options, hasher, jwtService);

        Assert.True(authService.IsAuthEnabled);

        var ok = authService.Authenticate("BRUNO", "SuperSegura#99");
        Assert.True(ok.Success);
        Assert.NotNull(ok.Token);
        Assert.Equal("bruno", ok.Token!.Username);

        var wrongPass = authService.Authenticate("bruno", "SenhaErrada");
        Assert.False(wrongPass.Success);
        Assert.Null(wrongPass.Token);

        var wrongUser = authService.Authenticate("hacker", "SuperSegura#99");
        Assert.False(wrongUser.Success);
        Assert.Null(wrongUser.Token);
    }

    [Fact]
    public void AuthOptions_IsConfigured_RequiresMinimum32CharSecretAndHash()
    {
        var shortSecret = new AuthOptions
        {
            Enabled = true,
            JwtSecret = "too-short",
            AdminUsername = "admin",
            AdminPasswordHash = "v1$100000$abc$def"
        };
        Assert.False(shortSecret.IsConfigured);

        var disabled = new AuthOptions
        {
            Enabled = false,
            JwtSecret = StrongTestSecret,
            AdminUsername = "admin",
            AdminPasswordHash = "v1$100000$abc$def"
        };
        Assert.False(disabled.IsConfigured);
        Assert.Equal(4, new AuthOptions().TokenExpirationHours);
    }
}
