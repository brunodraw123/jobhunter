using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace JobHunterApp.Services.Auth;

public record JwtTokenResult(string AccessToken, DateTime ExpiresAtUtc, string Username, string Role);

public interface IJwtTokenService
{
    JwtTokenResult GenerateToken(string username, string role = "Admin");
    TokenValidationParameters CreateValidationParameters();
    ClaimsPrincipal? ValidateToken(string token);
}

public class JwtTokenService : IJwtTokenService
{
    private readonly AuthOptions _options;

    public JwtTokenService(AuthOptions options)
    {
        _options = options;
    }

    public JwtTokenResult GenerateToken(string username, string role = "Admin")
    {
        if (string.IsNullOrWhiteSpace(_options.JwtSecret) || _options.JwtSecret.Length < 32)
            throw new InvalidOperationException("Auth:JwtSecret precisa ter pelo menos 32 caracteres.");

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.JwtSecret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        DateTime nowUtc = DateTime.UtcNow;
        int expHours = _options.TokenExpirationHours > 0 ? _options.TokenExpirationHours : 4;
        DateTime expiresUtc = nowUtc.AddHours(expHours);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, username),
            new Claim(JwtRegisteredClaimNames.UniqueName, username),
            new Claim(ClaimTypes.Name, username),
            new Claim(ClaimTypes.Role, role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: nowUtc,
            expires: expiresUtc,
            signingCredentials: credentials);

        string accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        return new JwtTokenResult(accessToken, expiresUtc, username, role);
    }

    public TokenValidationParameters CreateValidationParameters()
    {
        return CreateValidationParameters(_options);
    }

    public static TokenValidationParameters CreateValidationParameters(AuthOptions options)
    {
        string secret = !string.IsNullOrWhiteSpace(options.JwtSecret) && options.JwtSecret.Length >= 32
            ? options.JwtSecret
            : "JobHunterAI-Disabled-Placeholder-Key-Not-Used-In-Prod-000000";

        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = options.Issuer,
            ValidateAudience = true,
            ValidAudience = options.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
    }

    public ClaimsPrincipal? ValidateToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;

        try
        {
            var handler = new JwtSecurityTokenHandler();
            return handler.ValidateToken(token, CreateValidationParameters(), out _);
        }
        catch
        {
            return null;
        }
    }
}
