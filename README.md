# JobHunter AI

[![CI — Build & Tests](https://github.com/brunodraw123/jobhunter/actions/workflows/ci.yml/badge.svg)](https://github.com/brunodraw123/jobhunter/actions/workflows/ci.yml)

Plataforma Full Stack de **automação de busca, triagem híbrida (regras determinísticas + LLM) e auditoria de vagas** construída com **.NET 8**, **Microsoft Playwright**, **SQL Server (EF Core)**, **`Microsoft.Extensions.AI`** e **React**.

O sistema permite capturar, filtrar, auditar e (opcionalmente) submeter candidaturas com controle total de limites, parada imediata (*STOP*), histórico de consultas e seleção automática de currículo por stack e idioma.

---

## Principais Recursos

- **Busca Inteligente no LinkedIn e Indeed:** suporte a **Super Filtros Booleanos** (Nacional e Internacional), **Links Diretos Salvos** e execução em lote (*Pesquisa Geral*).
- **Suporte ao Novo Layout do LinkedIn (`/jobs/search-results`):** extração nativa dos cartões SDUI (`div[role="button"][componentkey^="job-card-component-ref-"]`) com fallback para o layout clássico.
- **Triagem Híbrida em Camadas:** filtros rápidos em C# (Easy Apply, elegibilidade PcD, senioridade, stack incompatível, idioma/escopo e deduplicação no SQL Server) combinados com apoio de IA (DeepSeek) para perguntas complexas de formulário.
- **Modos Seguros de Operação:** `CaptureOnly` (apenas mapeia e salva no banco), `Simulation` (teste offline) e `RealApply` (submissão controlada com limites e *STOP* imediato).
- **Observabilidade e Auditoria:** logs em tempo real no painel, tabela de auditoria com motivo exato de cada descarte (`JobAuditLogs`), histórico de buscas (`JobSearchQueries`) e diagnósticos de IA (`JobDiagnostics`).
- **Documentação Viva Integrada:** portal web em `/docs` (separando visão de **Usuário** e **Desenvolvedor**) + **Swagger / OpenAPI** em `/swagger`.

---

## Arquitetura em Alto Nível

```mermaid
flowchart LR
    UI["Painel Web React\n(http://localhost:5000)"] --> API["ASP.NET Core 8\nMinimal APIs"]
    DOCS["Portal de Docs\n(/docs + /swagger)"] --> API
    API --> SVC["JobHunterService\n(Orquestração e Scraping)"]
    SVC --> ENG["JobFilterEngine & ResumeSelector\n(SOLID + xUnit)"]
    SVC --> PW["Microsoft Playwright\n(Chromium + Sessão SDUI)"]
    SVC --> AI["AiFormAssistant + AnswerMemory\n(Microsoft.Extensions.AI / IChatClient)"]
    API --> DB["SQL Server\n(EF Core — JobHunterDb)"]
    SVC --> DB
```

---

## Início Rápido

```powershell
# 1. Crie seu perfil local a partir do modelo (ignorado pelo Git)
Copy-Item candidate_profile.example.json candidate_profile.json

# 2. Configure sua chave de IA em appsettings.Development.json (ignorado pelo Git)

# 3. Compile e execute a aplicação
dotnet run
```

Com o servidor no ar:
- **Painel Principal:** `http://localhost:5000`
- **Portal de Documentação (Usuário & Dev):** `http://localhost:5000/docs`
- **API Interativa (Swagger / OpenAPI):** `http://localhost:5000/swagger`

---

## Navegação da Documentação

### Para Usuários (Operação e Negócio)
- [Guia Rápido de Uso](docs/user/guia-rapido.md)
- [Filtros, Modos e Regras de Triagem](docs/user/filtros-e-modos.md)
- [Solução de Problemas (FAQ)](docs/user/solucao-problemas.md)

### Para Desenvolvedores (Técnico e Arquitetura)
- [Setup Local e Segurança](docs/dev/setup-local.md)
- [Arquitetura, Fluxos e Banco de Dados](docs/dev/arquitetura.md)
- [Roadmap de Evolução (SOLID, Clean Code & IA)](docs/dev/roadmap-evolucao.md)
- [ADR 001 — Automação com Playwright e Sessões](docs/dev/adr/001-automacao-playwright-sessao.md)
- [ADR 002 — Triagem Híbrida (Regras + LLM)](docs/dev/adr/002-triagem-hibrida-regras-e-llm.md)
