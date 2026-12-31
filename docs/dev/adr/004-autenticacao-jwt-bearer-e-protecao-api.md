# ADR 004 — Autenticação JWT Bearer, Hash PBKDF2-SHA256 e Proteção Fail-Closed

- **Status:** Aceita
- **Data:** 2026-12-29
- **Contexto:** Preparação de segurança para acesso remoto (homelab Linux / futura exposição via HTTPS com Caddy + DuckDNS)

---

## Contexto

Com a hospedagem do **JobHunter AI** em containers Docker no servidor Linux caseiro e o objetivo de acessá-lo remotamente, expor a API sem autenticação apresentava risco crítico: qualquer cliente na rede poderia disparar candidaturas reais na conta autenticada do LinkedIn ou limpar o banco de dados.

---

## Decisão

1. **Autenticação via JWT Bearer (`.NET 8` `Microsoft.AspNetCore.Authentication.JwtBearer`):**
   - Implementada camada coesa em `Services/Auth/` (`AuthOptions`, `PasswordHashService`, `JwtTokenService`, `AuthService`), totalmente desacoplada por interfaces (`IPasswordHashService`, `IJwtTokenService`, `IAuthService`).
   - O cliente envia o token assinado (HMAC-SHA256) no header padrão `Authorization: Bearer <token>`.
   - Um cookie auxiliar `HttpOnly` (`jh_access_token`, `SameSite=Lax`) é emitido no login apenas como fallback para navegação de navegador em `/docs`, sem expor o token em URLs.
   - O Swagger UI (`/swagger`) recebeu definição OpenAPI `Bearer` com botão nativo **Authorize**.
2. **Criptografia de senha em repouso (PBKDF2-HMAC-SHA256):**
   - Senhas nunca são armazenadas em texto puro. O hash segue o formato `v1$100000$<base64Salt>$<base64Hash>` com salt aleatório de 128 bits, 100.000 iterações e verificação em tempo constante (`CryptographicOperations.FixedTimeEquals`) para mitigar *timing attacks* e enumeração de usuário.
   - Adicionado modo CLI `dotnet run -- --hash-password` para geração local de hashes sem expor senhas no Git.
3. **Proteção contra força bruta (`AddRateLimiter`):**
   - Política particionada por IP no endpoint `POST /api/auth/login`: máximo de **5 tentativas por minuto** (retornando `429 Too Many Requests`).
4. **Middleware Fail-Closed (`ProtectedRoutePolicy`) e Blindagem de Front-end (Camada 1):**
   - Quando `Auth:Enabled=true` e devidamente configurado (`JwtSecret >= 32 chars` + `AdminPasswordHash`), a política centralizada em `Services/Auth/ProtectedRoutePolicy.cs` bloqueia sem autenticação:
     - Qualquer `/api/*` (exceto `/api/auth/*`) → `401 Unauthorized`;
     - O código do painel autenticado (`/app/dashboard.jsx`) → `401 Unauthorized` (a rota pública `/` entrega apenas a casca mínima de Login, sem expor o código do painel nem nomes de endpoints internos no DevTools antes do login);
     - Swagger (`/swagger` → redireciona para `/`; `/swagger/v1/swagger.json` → `401 Unauthorized`) e Portal `/docs` → redireciona para `/`;
     - Artefatos sensíveis (`/logs/`, `/debug/`, `/recordings/`, `*_debug.png`, `/step_*`) → `401 Unauthorized`.
5. **Security Headers HTTP (`SecurityHeadersMiddleware`) e Hardening do Kestrel:**
   - Cabeçalho `Server: Kestrel` desativado (`AddServerHeader = false`).
   - Middleware dedicado aplica `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Permissions-Policy`, `X-Permitted-Cross-Domain-Policies: none`, `Content-Security-Policy` restritiva, `Cache-Control: no-store` em `/api/*`, `/app/*`, `/swagger/*`, `/logs/*`, `/debug/*`, e `Strict-Transport-Security` (HSTS) automaticamente quando servido via HTTPS.
6. **Criptografia em trânsito (Caddy HTTPS + DuckDNS + `UseForwardedHeaders`):**
   - Adicionado `app.UseForwardedHeaders()` no topo do pipeline ASP.NET Core para restaurar o IP real do cliente (`X-Forwarded-For`) e o esquema HTTPS (`X-Forwarded-Proto`), ativando automaticamente `Strict-Transport-Security` (HSTS) e a flag `Secure` no cookie auxiliar.
   - Adicionados `Caddyfile` (terminação TLS automática via Let's Encrypt com compressão `zstd`/`gzip`) e os serviços opcionais `caddy` (`caddy:2-alpine`) + `duckdns` (`lscr.io/linuxserver/duckdns`) no `docker-compose.yml` sob o profile `https` (`COMPOSE_PROFILES=https`), permitindo trancar a porta `5000` em loopback (`127.0.0.1:5000`).

---

## Consequências

### Positivas
- **Zero regressão no desenvolvimento local:** `Auth:Enabled` vem `false` por padrão em `appsettings.json` e é ativado explicitamente via `appsettings.Development.json` ou `.env` no Docker.
- **Segurança por padrão (*Fail-Closed*):** novos endpoints `/api/*` criados no futuro já nascem protegidos automaticamente pelo middleware.
- **Testabilidade total:** toda a lógica de PBKDF2, geração/validação de JWT e login está coberta por testes unitários offline em `JobHunterApp.Tests/AuthServiceTests.cs`.

### Trade-offs
- Tokens JWT são *stateless* (válidos até expirar, padrão 4h); revogação imediata antes da expiração exige rotação do `Auth:JwtSecret` ou futura *denylist* se o sistema evoluir para multiusuário.
