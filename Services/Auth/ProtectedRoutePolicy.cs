using System;

namespace JobHunterApp.Services.Auth;

public enum RouteProtectionMode
{
    Public,
    RequireAuthJson,
    RequireAuthRedirect
}

/// <summary>
/// Política centralizada Fail-Closed para classificação de rotas protegidas quando Auth:Enabled=true.
/// Protege APIs, bundle autenticado do painel (/app/*), Swagger (/swagger/*), Docs (/docs/*) e artefatos sensíveis.
/// </summary>
public static class ProtectedRoutePolicy
{
    public static RouteProtectionMode Evaluate(string? rawPath)
    {
        string path = rawPath ?? "";

        if (path.StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase))
            return RouteProtectionMode.Public;

        // Endpoints da API
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            return RouteProtectionMode.RequireAuthJson;

        // Bundle do painel autenticado (só entregue após login válido!)
        if (path.Equals("/app", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/app/", StringComparison.OrdinalIgnoreCase))
            return RouteProtectionMode.RequireAuthJson;

        // Portal de Documentação Viva (/docs)
        if (path.Equals("/docs", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/docs/", StringComparison.OrdinalIgnoreCase))
            return RouteProtectionMode.RequireAuthRedirect;

        // Swagger / OpenAPI (esconde o mapa completo de endpoints de visitantes anônimos)
        if (path.Equals("/swagger", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/swagger/", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/swagger/index.html", StringComparison.OrdinalIgnoreCase))
            return RouteProtectionMode.RequireAuthRedirect;

        if (path.StartsWith("/swagger/", StringComparison.OrdinalIgnoreCase))
            return RouteProtectionMode.RequireAuthJson;

        // Artefatos sensíveis (logs, prints de falha, vídeos)
        bool isSensitiveStatic = path.StartsWith("/logs/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/debug/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/recordings/", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("_debug.png", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/step_", StringComparison.OrdinalIgnoreCase);

        if (isSensitiveStatic)
            return RouteProtectionMode.RequireAuthJson;

        return RouteProtectionMode.Public;
    }

    public static bool ShouldDisableCaching(string? rawPath)
    {
        string path = rawPath ?? "";
        return path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/app/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/swagger/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/logs/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/debug/", StringComparison.OrdinalIgnoreCase);
    }
}
