# Arquitetura, Fluxos e Modelo de Dados

Documentação técnica da arquitetura atual do **JobHunter AI**, seus fluxos principais, responsabilidades de cada módulo e estrutura do banco SQL Server.

> Para o contrato interativo e payloads de todos os endpoints HTTP, abra o **[Swagger / OpenAPI](/swagger)**.

---

## 1. Visão Geral dos Componentes

```mermaid
flowchart TB
    subgraph Client["Camada de Apresentação (wwwroot)"]
        DASH["index.html (React SPA)"]
        DOCPORTAL["docs/index.html (Portal Docs Viva)"]
        SWAGGER["Swagger UI (/swagger)"]
    end

    subgraph WebHost["ASP.NET Core 8 (Program.cs)"]
        API["Minimal APIs (/api/*)"]
        DOCAPI["Docs API (/api/docs/*)"]
    end

    subgraph Core["Camada de Serviços (Services/)"]
        JH["JobHunterService\n(Orquestração, Scraping e Autofill)"]
        FE["JobFilterEngine (IJobFilterEngine)\n(Triagem Determinística — 60 testes xUnit)"]
        RS["ResumeSelector (IResumeSelector)\n(Idioma, Stack e Seleção de CV — 9 testes xUnit)"]
        AI["AiFormAssistant (IAiFormAssistant)\n(Microsoft.Extensions.AI / IChatClient + Lote AI-First)"]
        MEM["AnswerMemoryService (IAnswerMemoryService)\n(Cache 0ms + SQL Server LearnedAnswers)"]
    end

    subgraph Infra["Infraestrutura Externa e Persistência"]
        PW["Microsoft Playwright (Chromium)"]
        LLM["Cloud LLM API (DeepSeek / OpenAI / Gemini compat)"]
        SQL["SQL Server (JobHunterDb via EF Core)"]
        FS["Arquivos Locais (CVs/, *_state.json, docs/)"]
    end

    DASH --> API
    DOCPORTAL --> DOCAPI
    SWAGGER --> API
    API --> JH
    API --> SQL
    API --> AI
    API --> MEM
    DOCAPI --> FS
    JH --> FE
    JH --> RS
    JH --> PW
    JH --> AI
    JH --> MEM
    JH --> SQL
    JH --> FS
    AI --> LLM
    MEM --> SQL
```

---

## 2. Estrutura de Pastas Atual

| Caminho | Responsabilidade |
|---|---|
| `Program.cs` | Bootstrap ASP.NET Core, modo CLI `--login-indeed`, Minimal APIs, Swagger/OpenAPI, Docs API e inicialização do banco. |
| `Services/JobHunterService.cs` | Motor principal (Singleton): ciclo de execução, fila em lote, raspagem LinkedIn/Indeed e preenchimento de formulários (delega triagem para `IJobFilterEngine` e seleção de CV/idioma para `IResumeSelector`). |
| `Services/Filtering/` | `IJobFilterEngine` + `JobFilterEngine`: motor puro e determinístico de triagem (senioridade, stack `.NET`/React, PcD, títulos genéricos e validação ao vivo). |
| `Services/Resume/` | `IResumeSelector` + `ResumeSelector`: detecção linguística (PT/EN com limpeza de ruído da UI), detecção de stack e mapeamento configurável de currículos (`JobHunter:Resumes`). |
| `Services/AI/` | `IAiFormAssistant` + `AiFormAssistant` (`Microsoft.Extensions.AI` `IChatClient`), `CandidatePromptBuilder` (100% dinâmico via perfil) e `IAnswerMemoryService` / `AnswerMemoryService` (cache 0 ms + SQL Server `LearnedAnswers`). |
| `Services/Auth/` | `AuthOptions`, `PasswordHashService` (PBKDF2-SHA256 + Salt), `JwtTokenService` (JWT Bearer HMAC-SHA256), `AuthService`, `ProtectedRoutePolicy` (Fail-Closed para `/api/*`, `/app/*`, `/swagger/*`, `/docs/*` e artefatos) e `SecurityHeadersMiddleware` (CSP, Clickjacking, nosniff, Referrer, no-store e HSTS). |
| `JobHunterApp.Tests/` | Suíte de testes automatizados em **xUnit** (`JobFilterEngineTests`, `ResumeSelectorTests`, `AiFormAssistantTests`, `AnswerMemoryAndEvalsTests`, `AuthServiceTests` — cobrindo filtros, CV, `IChatClient`, memória de respostas, Evals de IA e segurança JWT/PBKDF2/Headers). |
| `Data/JobHunterDbContext.cs` | Contexto EF Core mapeando as 6 tabelas do SQL Server (`JobApplications`, `JobDiagnostics`, `JobSearchQueries`, `JobAuditLogs`, `SavedSearches` e `LearnedAnswers`) e índices únicos. |
| `Models/*.cs` | Entidades de persistência e modelo `CandidateProfile`. |
| `wwwroot/index.html` | Casca pública enxuta de autenticação (`LoginScreen` + `AuthGate` + interceptor JWT Bearer); só solicita o painel após login válido. |
| `wwwroot/app/dashboard.jsx` | Painel SPA em React protegido por autenticação (controles de execução, Super Filtros, Links Salvos, fila, tabela de vagas, gráficos e auditoria — bloqueado com `401` para visitantes anônimos). |
| `wwwroot/docs/index.html` | Portal web de documentação viva renderizando `docs/**/*.md` com Mermaid e alternância Usuário/Desenvolvedor. |
| `docs/` | Documentação *Docs-as-Code* separada em `user/`, `dev/` e `dev/adr/`. |
| `AGENTS.md` e `.agents/` | Customizações de Engenharia Assistida por IA: **Rules** (`privacy`, `living-docs`, `git-commits`) e **Skills** (`audit-filters-health`, `check-linkedin-health`, `debug-linkedin-dom`, `debug-failed-apply`, `solid-refactor-step`). |

---

## 3. Fluxo de Execução de uma Busca (`StartHuntAsync`)

```mermaid
sequenceDiagram
    participant U as Painel React
    participant API as Minimal API (/api/hunt/start)
    participant S as JobHunterService
    participant PW as Playwright (Chromium)
    participant DB as SQL Server
    participant AI as DeepSeekService

    U->>API: POST /api/hunt/start (HuntOptions)
    API-->>U: 200 OK (Automação iniciada)
    API->>S: ExecuteLiveHuntWorkflowAsync
    S->>PW: Carrega sessão (*_state.json) e abre URL de busca
    PW-->>S: Renderiza lista (SDUI ou layout clássico) e extrai até 25 cards
    S->>DB: Registra consulta em JobSearchQueries
    S->>S: Aplica funil (Easy Apply, PcD, Senioridade, Stack, Escopo)
    S->>DB: Deduplica contra JobApplications e grava descartes em JobAuditLogs
    loop Para cada vaga aprovada até o limite
        alt Modo CaptureOnly
            S->>DB: Salva vaga com status 'Capturada'
        else Modo RealApply
            S->>PW: Abre vaga, extrai descrição completa e valida stack ao vivo
            S->>PW: Anexa CV selecionado e preenche campos (DOM + heurísticas)
            opt Pergunta aberta ou modal travado
                S->>AI: Solicita resposta / plano de ações JSON
                AI-->>S: Retorna valor ou ações (fill/click/select)
            end
            S->>DB: Atualiza status em JobApplications e grava JobDiagnostics
        end
    end
```

> **Nota de leitura do diagrama:** este diagrama de sequência é uma **visão simplificada do fluxo principal** (disparo da automação e processamento interno). Ele omite propositalmente as múltiplas chamadas periódicas de consulta entre o painel e a API, detalhadas na seção abaixo.

---

## 4. Assincronismo e Atualização da Tela em Tempo Real (Polling Adaptativo)

### Por que as operações são assíncronas (`async/await` + execução em segundo plano)?
Praticamente toda a aplicação é **I/O-bound** (espera por rede, navegador ou banco de dados — não processamento pesado de CPU):
- **Acesso a I/O externo:** navegação e renderização no Chromium (**Playwright**), consultas no **SQL Server** (EF Core) e chamadas HTTP para a **API DeepSeek**. Usar `async/await` evita bloquear threads do servidor ASP.NET Core enquanto espera essas respostas.
- **Desacoplamento da requisição HTTP (longa duração):** uma busca ou fila em lote pode levar de **30 segundos a vários minutos**. Se `POST /api/hunt/start` ficasse preso esperando o robô terminar, o navegador sofreria **timeout**, a interface travaria e você não conseguiria clicar em **STOP** nem acompanhar os logs ao vivo. Por isso o endpoint dispara o trabalho em segundo plano e devolve `200 OK` imediatamente.
- **Cancelamento cooperativo:** todas as etapas recebem um `CancellationToken`, permitindo interromper a execução de forma segura assim que o usuário aciona `POST /api/hunt/stop`.

> *Nota arquitetural:* atualmente o disparo usa `_ = service.StartHuntAsync(req)` (*fire-and-forget* em `Singleton`). A evolução planejada no [Roadmap](roadmap-evolucao.md) é migrar para `BackgroundService` + `Channel<T>` para fila gerenciada pelo host.

### Como a tela atualiza sem recarregar a página?
O painel React **não depende da resposta do `POST /api/hunt/start`** para desenhar os resultados — ele usa **Polling Adaptativo** (`setInterval` em `wwwroot/index.html` com tick base de `2s`), ajustando a frequência conforme o estado do robô e se a aba está visível (`visibilitychange`):

```mermaid
sequenceDiagram
    participant UI as Painel React (setInterval 2s)
    participant API as Minimal API
    participant MEM as JobHunterService (Logs em Memória)
    participant DB as SQL Server

    UI->>API: POST /api/hunt/start
    API-->>UI: 200 OK (imediato)
    loop Enquanto o painel estiver aberto
        UI->>API: GET /api/hunt/status (2s rodando / 4s ocioso)
        API->>MEM: Lê isRunning + logs recentes
        API-->>UI: JSON { isRunning, logs[] } -> atualiza Terminal
        UI->>API: GET /api/applications + /api/audit-logs + /api/diagnostics (8s rodando / 30s ocioso)
        API->>DB: Consulta registros mais recentes
        API-->>UI: JSON atualizado -> atualiza Tabelas e Gráficos
    end
```

| Recurso atualizado na tela | Endpoint consultado | Rodando (aba ativa) | Ocioso (aba ativa) | Aba minimizada / em segundo plano |
|---|---|---|---|---|
| **Status + Terminal de Logs** | `GET /api/hunt/status` | A cada **2s** | A cada **4s** | A cada **20s** |
| **Vagas, Auditoria, Diagnósticos e Vídeo** | `/api/applications`, `/api/audit-logs`, `/api/diagnostics`, `/api/recordings/status` | A cada **8s** | A cada **30s** | A cada **20s** *(apenas se rodando)* |
| **Histórico de Buscas, Links Salvos e CVs** | `/api/queries`, `/api/saved-searches`, `/api/resumes` | A cada **60s** | A cada **60s** | Pausado |

> **Evolução possível (padrão de mercado):** o polling adaptativo funciona muito bem para uso local de 1 usuário pela simplicidade; em cenários multiusuário ou menor latência, o próximo passo natural seria **Server-Sent Events (SSE)** ou **SignalR (WebSockets)** para o servidor empurrar os logs e eventos diretamente ao front-end.

---

## 5. Modelo de Dados (SQL Server — `JobHunterDb`)

```mermaid
erDiagram
    JobApplications {
        int Id PK
        string Platform
        string ExternalJobId
        string JobTitle
        string Company
        string Location
        string JobUrl
        string DetectedStack
        string ResumeUsed
        string Status
        bool IsSimulation
        datetime AppliedAt
        datetime CreatedAt
    }

    JobDiagnostics {
        int Id PK
        int JobApplicationId FK
        string JobTitle
        string Company
        int StepNumber
        string IssueDetected
        string AiDiagnosis
        string AiActionsExecuted
        bool Resolved
        datetime CreatedAt
    }

    JobSearchQueries {
        int Id PK
        string Platform
        string SearchUrl
        string QueryParams
        string Scope
        string TargetStack
        string DatePosted
        int ResultsFound
        datetime CreatedAt
    }

    JobAuditLogs {
        int Id PK
        string JobTitle
        string Company
        string Location
        string JobUrl
        string Platform
        string Decision
        string RejectionReason
        string MatchDetails
        datetime CreatedAt
    }

    SavedSearches {
        int Id PK
        string Title
        string SearchUrl
        string Description
        datetime CreatedAt
    }

    LearnedAnswers {
        int Id PK
        string NormalizedQuestion UK
        string OriginalQuestion
        string FieldType
        string Answer
        string Source
        int HitCount
        datetime LastUsedAt
        datetime CreatedAt
    }

    JobApplications ||--o{ JobDiagnostics : "registra diagnósticos"
```

> **Garantia de idempotência:** `JobApplications` possui índice único composto em `(Platform, ExternalJobId)` definido em `JobHunterDbContext.OnModelCreating`, impedindo duplicidade de candidaturas.

---

## 6. Raspagem no Novo Layout SDUI do LinkedIn

O LinkedIn passou a redirecionar `/jobs/search/` para `/jobs/search-results/` usando componentes SDUI sem links `<a href="/jobs/view/...">` nos cards da lista.  
O raspador em `ScrapeLinkedInLiveAsync` opera em estratégia de duas camadas:
1. **Seletor primário (SDUI):** `div[role="button"][componentkey^="job-card-component-ref-"]` — extrai o ID diretamente de `componentkey`, monta `https://www.linkedin.com/jobs/view/{id}/` e lê título limpo, empresa, localização e badge *Easy Apply* dos parágrafos internos.
2. **Fallback (Layout Clássico):** `div.job-card-container`, `li[data-occludable-job-id]` e seletores tradicionais caso o LinkedIn retorne o DOM anterior.

---

## 7. Débito Técnico Conhecido

Os pontos atuais de melhoria arquitetural (quebra da God Class `JobHunterService.cs`, modularização do front-end, `BackgroundService + Channel<T>`, EF Core Migrations, xUnit, `Microsoft.Extensions.AI` e MCP Server) estão documentados e priorizados em **[Roadmap de Evolução (SOLID, Clean Code & IA)](roadmap-evolucao.md)**.
