# Setup Local e Segurança

Guia para desenvolvedores clonarem, configurarem e executarem o **JobHunter AI** localmente com segurança.

---

## 1. Pré-requisitos

- **.NET 8 SDK** (`dotnet --version` >= `8.0`)
- **SQL Server** local (Express, Developer ou LocalDB) acessível via `Integrated Security` ou connection string customizada
- **Browsers do Microsoft Playwright** (Chromium)

---

## 2. Passo a Passo de Instalação

```powershell
# 1. Clonar o repositório
git clone https://github.com/brunodraw123/jobhunter.git
cd jobhunter

# 2. Restaurar pacotes e compilar
dotnet build

# 3. Instalar o navegador Chromium do Playwright (apenas na primeira vez)
pwsh bin/Debug/net8.0/playwright.ps1 install chromium
```

---

## 3. Configuração de Segredos e Perfil Local

Por segurança, **nenhuma chave de API, dado pessoal ou cookie de sessão é versionado no Git** (todos estão protegidos no `.gitignore`).

### 3.1 Perfil do Candidato (`candidate_profile.json`)
Crie seu arquivo local a partir do modelo:

```powershell
Copy-Item candidate_profile.example.json candidate_profile.json
```

Edite `candidate_profile.json` com seus dados reais (nome, e-mail, telefone, cidade, LinkedIn, pretensão salarial e anos de experiência).

### 3.2 Chave de IA e Banco (`appsettings.Development.json`)
Crie ou edite `appsettings.Development.json` na raiz do projeto (ignorado pelo Git):

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "JobHunter": {
    "Resumes": {
      "Backend": "Seu_CV_NET_Backend.docx",
      "FullstackReact": "Seu_CV_Fullstack_NET_React.docx",
      "FullstackAngular": "Seu_CV_Fullstack_NET_Angular.docx"
    }
  },
  "DeepSeek": {
    "ApiKey": "sua-chave-deepseek-aqui",
    "BaseUrl": "https://api.deepseek.com",
    "Model": "deepseek-chat"
  }
}
```

> **Diretório de currículos e CORS:** em `appsettings.json`, `JobHunter:CvDirectory` vem como `null` (resolvendo automaticamente para `<raiz-do-projeto>/CVs`), `JobHunter:Resumes` define os nomes padrão dos arquivos `.docx` (sobrescritos no `appsettings.Development.json` local) e `Cors:AllowedOrigins` restringe a API às origens locais (`http://localhost:5000` e `http://127.0.0.1:5000`).

---

## 4. Executando a Aplicação

```powershell
# Sobe o servidor em ambiente Development (carrega appsettings.Development.json) na porta 5000
dotnet run
```

URLs disponíveis ao iniciar:
- **Painel Principal:** `http://localhost:5000`
- **Portal de Documentação Viva:** `http://localhost:5000/docs`
- **Swagger / OpenAPI:** `http://localhost:5000/swagger`

### Modo Auxiliar CLI (Login Indeed e Hash de Senha JWT)
```powershell
# Autenticação manual no Indeed (gera indeed_state.json)
dotnet run -- --login-indeed

# Gerar hash seguro PBKDF2-SHA256 para habilitar a Tela de Login (JWT Bearer)
dotnet run -- --hash-password "SuaSenhaForteAqui"
```
Copie o hash gerado (`v1$100000$...`) para `Auth:AdminPasswordHash` (em `appsettings.Development.json`) ou `AUTH_ADMIN_PASSWORD_HASH` (no `.env` do Docker), defina `Auth:Enabled = true` e um `JwtSecret` aleatório de pelo menos 32 caracteres.

---

## 5. Execução via Docker & Homelab (Ubuntu Server Linux)

O projeto possui suporte completo a containers Linux (`Dockerfile` multi-stage + `docker-compose.yml` com `JobHunterApp` em modo `Headless: true` e **SQL Server 2022 Express** com limite configurável de RAM).

### Preparação automática no Ubuntu Server 24.04 LTS
```bash
git clone https://github.com/brunodraw123/jobhunter.git
cd jobhunter
chmod +x scripts/setup-homelab.sh
sudo ./scripts/setup-homelab.sh
```
O script configura tampa fechada sem suspender (`HandleLidSwitch=ignore`), swap de 2 GB, **Docker Engine + Compose** e **Tailscale** (acesso remoto privado pelo celular sem abrir portas no roteador).

### Subindo os containers
```bash
# 1. Crie o .env local (ignorado pelo Git) a partir do modelo
cp .env.example .env
nano .env

# 2. Copie do PC principal para a raiz do projeto no servidor:
#    candidate_profile.json, linkedin_state.json e a pasta CVs/

# 3. Construa e suba App + Banco em segundo plano
docker compose up -d --build
```
> **Login em servidor sem interface gráfica:** realize o login normalmente no PC principal (com tela) e copie o arquivo `linkedin_state.json` atualizado para a pasta mapeada no servidor Linux. O container Chromium *headless* reaproveita a sessão automaticamente.

### Acesso Remoto com HTTPS Automático (Caddy + DuckDNS)
Para expor o servidor Linux com HTTPS válido (Let's Encrypt) e atualização automática de IP dinâmico:
1. No `.env` do servidor (ignorado pelo Git), habilite `AUTH_ENABLED=true` (com segredo JWT + hash PBKDF2) e ative o profile `https`:
   - `COMPOSE_PROFILES=https`
   - `APP_HTTP_BIND=127.0.0.1:5000` (tranca a porta HTTP 5000 localmente, forçando todo acesso externo a passar pelo Caddy)
   - `PUBLIC_DOMAIN`, `PUBLIC_ORIGIN`, `DUCKDNS_SUBDOMAIN` e `DUCKDNS_TOKEN`
2. No firewall (`ufw`) do servidor, libere apenas `80/tcp` e `443/tcp` para a internet (mantendo `22` e `1433` restritos à LAN) e configure Port Forwarding das portas `80` e `443` no roteador para o servidor.
3. Execute `docker compose up -d --build` — os containers `jobhunter-caddy` e `jobhunter-duckdns` sobem automaticamente ao lado do app e do SQL Server.

---

## 6. Checklist de Segurança antes de Commits

Nunca suba para o Git (nem para imagens Docker via `.dockerignore`):
- `appsettings.Development.json`, `.env` ou chaves `sk-...` (apenas `.env.example` com placeholders é versionado)
- `candidate_profile.json` e pasta `CVs/`
- `linkedin_state.json`, `indeed_state.json` ou `*_state.json`
- Logs e prints de debug (`wwwroot/logs/`, `wwwroot/debug/`, `wwwroot/audit_log.txt`, `wwwroot/*_debug.png`)
