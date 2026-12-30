using System;
using System.Security.Cryptography;
using System.Text;

namespace JobHunterApp.Services.Auth;

public record AuthLoginResult(bool Success, JwtTokenResult? Token = null, string? ErrorMessage = null);

public interface IAuthService
{
    bool IsAuthEnabled { get; }
    AuthLoginResult Authenticate(string username, string password);
}

public class AuthService : IAuthService
{
    private readonly AuthOptions _options;
    private readonly IPasswordHashService _passwordHasher;
    private readonly IJwtTokenService _jwtTokenService;

    public bool IsAuthEnabled => _options.IsConfigured;

    public AuthService(
        AuthOptions options,
        IPasswordHashService passwordHasher,
        IJwtTokenService jwtTokenService)
    {
        _options = options;
        _passwordHasher = passwordHasher;
        _jwtTokenService = jwtTokenService;
    }

    public AuthLoginResult Authenticate(string username, string password)
    {
        if (!IsAuthEnabled)
        {
            return new AuthLoginResult(false, null, "Autenticação não está habilitada neste ambiente.");
        }

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return new AuthLoginResult(false, null, "Usuário e senha são obrigatórios.");
        }

        // Comparação em tempo constante do usuário (case-insensitive normalizado) + PBKDF2 da senha
        byte[] expectedUserBytes = Encoding.UTF8.GetBytes(_options.AdminUsername.Trim().ToLowerInvariant());
        byte[] providedUserBytes = Encoding.UTF8.GetBytes(username.Trim().ToLowerInvariant());
        bool userMatches = expectedUserBytes.Length == providedUserBytes.Length &&
                           CryptographicOperations.FixedTimeEquals(expectedUserBytes, providedUserBytes);

        // Sempre executa VerifyPassword mesmo se o usuário não bater, prevenindo enumeração por tempo de resposta
        bool passwordMatches = _passwordHasher.VerifyPassword(password, _options.AdminPasswordHash);

        if (!userMatches || !passwordMatches)
        {
            return new AuthLoginResult(false, null, "Usuário ou senha inválidos.");
        }

        var token = _jwtTokenService.GenerateToken(_options.AdminUsername.Trim(), "Admin");
        return new AuthLoginResult(true, token);
    }
}
