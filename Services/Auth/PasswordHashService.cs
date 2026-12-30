using System;
using System.Security.Cryptography;

namespace JobHunterApp.Services.Auth;

public interface IPasswordHashService
{
    string HashPassword(string password);
    bool VerifyPassword(string password, string storedHash);
}

/// <summary>
/// Criptografia de senhas em repouso usando PBKDF2-HMAC-SHA256 com salt aleatório de 128 bits
/// e comparação em tempo constante (proteção contra timing attacks).
/// Formato: v1$&lt;iterations&gt;$&lt;base64Salt&gt;$&lt;base64Hash&gt;
/// </summary>
public class PasswordHashService : IPasswordHashService
{
    private const string VersionPrefix = "v1";
    private const int DefaultIterations = 100_000;
    private const int SaltSize = 16; // 128 bits
    private const int KeySize = 32;  // 256 bits

    public string HashPassword(string password)
    {
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("A senha não pode ser vazia.", nameof(password));

        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, DefaultIterations, HashAlgorithmName.SHA256, KeySize);

        return $"{VersionPrefix}${DefaultIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public bool VerifyPassword(string password, string storedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(storedHash))
            return false;

        string[] parts = storedHash.Trim().Split('$');
        if (parts.Length != 4 || parts[0] != VersionPrefix)
            return false;

        if (!int.TryParse(parts[1], out int iterations) || iterations < 10_000)
            return false;

        try
        {
            byte[] salt = Convert.FromBase64String(parts[2]);
            byte[] expectedHash = Convert.FromBase64String(parts[3]);

            byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expectedHash.Length);

            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }
        catch
        {
            return false;
        }
    }
}
