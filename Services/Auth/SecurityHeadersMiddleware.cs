using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace JobHunterApp.Services.Auth;

/// <summary>
/// Middleware de cabeçalhos HTTP de segurança (defesa em profundidade no navegador).
/// Protege contra Clickjacking, MIME sniffing, vazamento de Referrer, XSS básico e cache indevido.
/// </summary>
public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    // Política CSP calibrada para suportar React 18, Tailwind CDN, Babel, FontAwesome, Chart.js, Mermaid (/docs) e Swagger UI
    public const string DefaultContentSecurityPolicy =
        "default-src 'self'; " +
        "script-src 'self' 'unsafe-inline' 'unsafe-eval' https://cdn.tailwindcss.com https://unpkg.com https://cdn.jsdelivr.net https://cdnjs.cloudflare.com; " +
        "style-src 'self' 'unsafe-inline' https://cdnjs.cloudflare.com https://fonts.googleapis.com https://cdn.jsdelivr.net; " +
        "font-src 'self' data: https://cdnjs.cloudflare.com https://fonts.gstatic.com; " +
        "img-src 'self' data: blob: https:; " +
        "media-src 'self' blob:; " +
        "connect-src 'self'; " +
        "frame-ancestors 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'";

    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        ApplyHeaders(context);
        await _next(context);
    }

    public static void ApplyHeaders(HttpContext context)
    {
        var headers = context.Response.Headers;

        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
        headers["X-Permitted-Cross-Domain-Policies"] = "none";
        headers["Content-Security-Policy"] = DefaultContentSecurityPolicy;

        if (context.Request.IsHttps)
        {
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        }

        if (ProtectedRoutePolicy.ShouldDisableCaching(context.Request.Path.Value))
        {
            headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            headers["Pragma"] = "no-cache";
        }
    }
}
