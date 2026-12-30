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
4. **Middleware Fail-Closed:**
   - Quando `Auth:Enabled=true` e devidamente configurado (`JwtSecret >= 32 chars` + `AdminPasswordHash`), qualquer rota `/api/*` (exceto `/api/auth/*`), `/docs` e arquivos sensíveis (`/logs/`, `/debug/`, `*_debug.png`) exige autenticação válida, retornando `401 Unauthorized` por padrão.
5. **Criptografia em trânsito (Etapa 2 planejada):**
   - O uso de JWT Bearer em rede pública **exige HTTPS (TLS)** — a ser adicionado na Etapa 2 com **Caddy (Let's Encrypt automático) + DuckDNS** na frente do Kestrel.

---

## Consequências

### Positivas
- **Zero regressão no desenvolvimento local:** `Auth:Enabled` vem `false` por padrão em `appsettings.json` e é ativado explicitamente via `appsettings.Development.json` ou `.env` no Docker.
- **Segurança por padrão (*Fail-Closed*):** novos endpoints `/api/*` criados no futuro já nascem protegidos automaticamente pelo middleware.
- **Testabilidade total:** toda a lógica de PBKDF2, geração/validação de JWT e login está coberta por testes unitários offline em `JobHunterApp.Tests/AuthServiceTests.cs`.

### Trade-offs
- Tokens JWT são *stateless* (válidos até expirar, padrão 4h); revogação imediata antes da expiração exige rotação do `Auth:JwtSecret` ou futura *denylist* se o sistema evoluir para multiusuário.
