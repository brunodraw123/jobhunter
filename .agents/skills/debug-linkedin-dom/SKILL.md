---
name: debug-linkedin-dom
description: >-
  Diagnoses and fixes LinkedIn job search scraping failures when ResultsFound drops
  to 0 or 1 due to LinkedIn DOM/SDUI layout changes. Use when LinkedIn searches stop
  finding cards, return only 1 card, or misclassify Easy Apply jobs as external.
---

# Debug LinkedIn DOM

Runbook para inspecionar mudanças de DOM na busca do LinkedIn e restaurar a extração de cartões em `ScrapeLinkedInLiveAsync`.

## Regras de Segurança
- Respeite `.agents/rules/privacy.md`: nunca commite `linkedin_state.json`, prints de debug ou scripts temporários no repositório (coloque scripts temporários de inspeção fora do repo, no diretório de scratch).
- Use **sempre** `mode: "CaptureOnly"` na validação ao vivo — nunca `RealApply`.

## Passos

1. **Confirmar o sintoma nos dados:**
   - Verifique as últimas linhas de `wwwroot/logs/execution.log` procurando a URL final carregada (`Página carregada: ...`) e a contagem `X cards carregados na página!`.
   - Confirme que aparece `✅ [SESSÃO ATIVA]`. Se a sessão expirou, peça ao usuário para refazer login antes de mexer em seletores.
2. **Inspecionar o DOM real via Playwright (em scratch):**
   - Crie um console temporário `.NET 8` no diretório de scratch referenciando `Microsoft.Playwright` e carregando `linkedin_state.json`.
   - Navegue para uma URL de busca real (ex.: `desenvolvedor .NET` + `Brasil` + `f_WT=2` + `f_AL=true` + `f_TPR=r604800`), salve um screenshot e um dump JSON inspecionando:
     - `div[role="button"][componentkey^="job-card-component-ref-"]` (layout SDUI atual)
     - `div.job-card-container`, `li[data-occludable-job-id]` (layout clássico)
     - `iframes`, `shadowRoot` e ancestrais do texto `"Candidatura simplificada"` / `"Easy Apply"`.
3. **Atualizar o raspador com fallback:**
   - Em `Services/JobHunterService.cs` (ou futuro `LinkedInScraper`), atualize o seletor primário e o bloco JS de extração para capturar **ID**, **URL** (`https://www.linkedin.com/jobs/view/{id}/`), **título limpo**, **empresa**, **localização** e **badge Easy Apply**.
   - Preserve os seletores anteriores como fallback caso o LinkedIn sirva layouts diferentes em A/B testing.
4. **Compilar e validar ao vivo em `CaptureOnly`:**
   - Execute `dotnet build --nologo` (`0` erros).
   - Reinicie o servidor local e dispare um teste via `POST http://localhost:5000/api/hunt/start` com `mode: "CaptureOnly"` e `maxApplications: 3`.
5. **Sincronizar Documentação Viva (`.agents/rules/living-docs.md`):**
   - Se os seletores ou a estratégia de extração mudarem, atualize `docs/dev/arquitetura.md` e `docs/dev/adr/001-automacao-playwright-sessao.md`.

## Validação
- `dotnet build` passa com `0` erros.
- O teste ao vivo em `CaptureOnly` registra `>= 15` cartões carregados em `JobSearchQueries` e extrai título, empresa e selo Easy Apply corretamente em `execution.log`.
