namespace JobHunterApp.Services.Auth;

/// <summary>
/// Configurações fortemente tipadas de Autenticação e Autorização (seção "Auth" do appsettings / .env).
/// </summary>
public class AuthOptions
{
    public bool Enabled { get; set; } = false;
    public string JwtSecret { get; set; } = "";
    public string Issuer { get; set; } = "JobHunterAI";
    public string Audience { get; set; } = "JobHunterAI.Client";
    public int TokenExpirationHours { get; set; } = 4;
    public string AdminUsername { get; set; } = "admin";
    public string AdminPasswordHash { get; set; } = "";

    /// <summary>
    /// Retorna true somente quando a autenticação está habilitada e possui segredo JWT (>= 32 chars) e hash configurados.
    /// </summary>
    public bool IsConfigured =>
        Enabled &&
        !string.IsNullOrWhiteSpace(JwtSecret) &&
        JwtSecret.Length >= 32 &&
        !string.IsNullOrWhiteSpace(AdminUsername) &&
        !string.IsNullOrWhiteSpace(AdminPasswordHash);
}
