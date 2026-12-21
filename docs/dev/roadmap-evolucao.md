# Roadmap de Evolução: SOLID, Clean Code e Engenharia com IA

Este documento registra os pontos de melhoria arquitetural identificados no **JobHunter AI** e o plano incremental de refatoração para elevar o projeto a padrão de produção, aplicando **SOLID**, **Clean Code**, testes automatizados e práticas modernas de **IA em .NET**.

---

## Arquitetura-Alvo Após a Refatoração

```mermaid
flowchart LR
    UI["Front-End Modular\n(Vite + React + TypeScript)"] --> API["Minimal APIs\n(Endpoints/*.cs)"]
    MCP["JobHunterApp.McpServer\n(MCP em C#)"] --> ORCH
    API --> QUEUE["BackgroundService\n+ Channel"]
    QUEUE --> ORCH["HuntOrchestrator"]
    ORCH --> SCRAPER["IJobPlatformScraper\n(LinkedIn / Indeed)"]
    ORCH --> FILTER["JobFilterEngine\n(Coberto por xUnit)"]
    ORCH --> MATCH["JobMatcherService\n(Embeddings / RAG)"]
    ORCH --> AI["IAiFormAssistant\n(Microsoft.Extensions.AI)"]
    AI --> EVALS["Evals de IA\n+ OpenTelemetry"]
    ORCH --> DB["SQL Server\n(EF Core Migrations)"]
```

---

## Diagnóstico de Dívida Técnica Atual

| Ponto Atual | Problema (Clean Code / SOLID) | Direção de Melhoria |
|---|---|---|
| `Services/JobHunterService.cs` (`~6.630 linhas`) | **Violação de SRP (God Class em refatoração):** já teve as quebras de linha normalizadas e `JobFilterEngine` + `ResumeSelector` extraídos; ainda concentra Playwright, scraping de 2 plataformas, preenchimento de modal, logs e persistência. | Continuar quebra em serviços pequenos e coesos (`IJobPlatformScraper`, `IFormAutofillEngine`). |
| `wwwroot/index.html` (`~5.100 linhas`) | **Monólito de Front-End:** React, estado, gráficos e estilos em um único arquivo HTML sem tipagem estática. | Migrar para **Vite + React + TypeScript** com componentes por domínio e cliente HTTP tipado. |
| `Program.cs` (`~700 linhas`) | Mistura CLI, ~20 endpoints, DDL manual via `ExecuteSqlRaw` e seed pessoal hardcoded. | Modularizar endpoints (`Endpoints/*.cs`), adotar **EF Core Migrations** reais e remover seed hardcoded. |
| `Services/DeepSeekService.cs` | **Violação de DIP:** acoplado ao DeepSeek; parsing manual de JSON com `IndexOf('[')`; regras de perfil duplicadas no prompt. | Abstrair via **`Microsoft.Extensions.AI` (`IChatClient`)** + **Structured Outputs** (JSON Schema) + prompts 100% orientados a `CandidateProfile`. |
| Execução assíncrona (`_ = service.StartHuntAsync`) | *Fire-and-forget* em `Singleton` dificulta cancelamento limpo, concorrência e observabilidade de erros. | Migrar para fila em `System.Threading.Channels` + `BackgroundService` (`IHostedService`). |
| Testes automatizados (`JobHunterApp.Tests`) | Cobertura de **69 testes xUnit** (`JobFilterEngine` + `ResumeSelector`); ainda faltam **Evals** para prompts de IA e testes de scrapers. | Expandir `JobHunterApp.Tests` a cada módulo extraído e adicionar suíte de **Evals** para prompts de IA. |
| CORS restrito (`Program.cs`) | ~~CORS permissivo~~ **Resolvido na Fase 1:** restrito a origens locais configuráveis via `Cors:AllowedOrigins` em `appsettings.json`. | Manter origens explícitas por ambiente. |

---

## Plano Incremental de Execução (Checklist Vivo)

### Fase 1 — SOLID, Clean Code e Testes Unitários (`xUnit`) — ✅ Concluída
- [x] Normalizar quebras de linha em `Services/JobHunterService.cs`.
- [x] Extrair regras puras para `Services/Filtering/JobFilterEngine.cs` + `IJobFilterEngine` (`IsSeniorOrIntern`, `HasDotNetOrCSharp`, `HasReactOrFrontend`, `IsPcdExclusive`, `HasIncompatibleTechInTitle`, `IsGenericDevTitle` e `EvaluateInitialScreening`).
- [x] Extrair `Services/Resume/ResumeSelector.cs` + `IResumeSelector` (`AnalyzeJob`, detecção de idioma/stack configurável via `JobHunter:Resumes` e fallback de arquivo em `CVs/`).
- [x] Criar projeto `JobHunterApp.Tests` (xUnit) cobrindo filtros, idiomas, stacks, ruído de UI do LinkedIn e fallback de CV — **69/69 testes passando**.
- [x] Restringir CORS em `Program.cs` (`Cors:AllowedOrigins`) e limpar textos pessoais padrão remanescentes em `Models/CandidateProfile.cs`.

### Fase 2 — Desacoplamento de Scraping e Organização de `Program.cs`
- [ ] Criar interface `IJobPlatformScraper` (OCP/DIP) e separar `LinkedInScraper` e `IndeedScraper`.
- [ ] Extrair preenchimento de formulários para `EasyApplyFormFiller` e `IndeedFormFiller`.
- [ ] Separar Minimal APIs em `Endpoints/HuntEndpoints.cs`, `Endpoints/ApplicationEndpoints.cs`, `Endpoints/AuditEndpoints.cs` e `Endpoints/DocsEndpoints.cs`.
- [ ] Substituir `EnsureCreated()` + `CREATE TABLE` manual por **EF Core Migrations** (`dotnet ef migrations add`).

### Fase 3 — Engenharia de IA Moderna no .NET
- [ ] Introduzir `IAiFormAssistant` usando **`Microsoft.Extensions.AI` (`IChatClient`)** para suportar DeepSeek, Gemini ou OpenAI via configuração na nuvem.
- [ ] Adotar estratégia **AI-First por etapa** (1 lote JSON estruturado por página para perguntas customizadas, eliminando chutes genéricos de `if/else`) + **Memória de Respostas (*Answer Memory*)** no SQL Server para reutilizar respostas validadas em 0 ms.
- [ ] Trocar parsing manual de texto por **Structured Outputs** tipados (`List<FormAction>`).
- [ ] Criar suíte de **Evals de IA** (`AiEvalsTests.cs`) com ~20 perguntas reais de formulários (e snapshots da Caixa-Preta) para medir precisão antes/depois de mudanças de prompt ou modelo.
- [ ] Implementar `JobMatcherService` com **Embeddings / RAG** para calcular *Match Score (0–100%)* entre a vaga e os currículos.

### Fase 4 — Concorrência, MCP Server e Observabilidade
- [ ] Substituir *fire-and-forget* por `Channel<HuntRequest>` + `HuntWorker : BackgroundService`.
- [ ] Criar projeto `JobHunterApp.McpServer` (Console .NET 8 com SDK oficial MCP) expondo tools seguras (`list_captured_jobs`, `get_audit_summary`, `trigger_safe_capture`).
- [ ] Adicionar instrumentação com **OpenTelemetry** (latência de raspagem, tokens consumidos e taxa de aprovação dos filtros).

### Fase 5 — Front-End Moderno (Vite + React + TypeScript)
- [ ] Criar pasta `frontend/` com Vite + React + TypeScript + Tailwind e build apontando para `wwwroot/`.
- [ ] Quebrar o painel atual em componentes reutilizáveis (`ControlPanel`, `SuperFilters`, `BatchQueue`, `ApplicationsTable`, `AnalyticsDashboard`, `AuditLogs`, `LiveTerminal`).
- [ ] Avaliar publicação da pasta `docs/` no **GitHub Pages** via VitePress + GitHub Actions.
