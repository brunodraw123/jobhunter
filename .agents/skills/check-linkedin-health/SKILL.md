---
name: check-linkedin-health
description: >-
  Runs a read-only LinkedIn layout & DOM Drift canary health check by analyzing
  recent SQL Server search counts, modal isolation, CV selector telemetry, Answer
  Memory stats, and dom-drift snapshots without submitting any applications. Use
  when the user asks to check if LinkedIn changed its layout, verify scraper/modal
  health before applying, or inspect DOM drift alerts.
---

# Check LinkedIn Health (Canário de Layout / DOM Drift)

Skill preventiva de **Synthetic Monitoring / DOM Drift Detection** para identificar mudanças de layout do LinkedIn (busca SDUI, modal Easy Apply e seletor de currículo) **antes** de perder candidaturas ou enviar o currículo errado.

## Regras de Segurança
- **100% somente-leitura por padrão:** nunca dispare `RealApply`.
- Se precisar de um teste ao vivo complementar no navegador, use **exclusivamente** `mode: "CaptureOnly"` (`maxApplications: 3`) conforme `.agents/rules/privacy.md`.
- Nunca commite `wwwroot/debug/dom-drift/`, `wwwroot/debug/failures/` ou `linkedin_state.json`.

## Passos

1. **Executar o boletim de saúde (Canário de DOM):**
   Rode o script auxiliar [linkedin-health.ps1](./scripts/linkedin-health.ps1):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\.agents\skills\check-linkedin-health\scripts\linkedin-health.ps1
   ```
2. **Interpretar os 5 indicadores do boletim:**
   - **Busca de Vagas (`JobSearchQueries`):** `OK` se buscas recentes trouxerem `>= 5` cards; `ALERTA DOM DRIFT` se `ResultsFound <= 1`.
   - **Isolamento do Modal (`[BOTÕES NO MODAL]`):** `OK` se os botões listados forem apenas do modal (`Avançar`, `Voltar`, `Carregar currículo`, `Enviar candidatura`); `ALERTA DOM DRIFT` se vazar menu global (`Pular para pesquisa` / `Skip to search`).
   - **Seletor de Currículo (Etapa 2):** `OK` se toda ocorrência de `Seção de currículo confirmada` for seguida de `CURRÍCULOS NA CONTA` ou `CURRÍCULO ANEXADO`; `ALERTA DOM DRIFT` se detectar `0` currículos.
   - **Motor AI-First & Memória (`LearnedAnswers`):** reporta total de respostas aprendidas e economias (`SUM(HitCount)`).
   - **Sessão e Snapshots (`linkedin_state.json` & `wwwroot/debug/dom-drift/`):** avisa se a sessão tem mais de 14 dias ou se o app gravou algum alerta automático de `DOM DRIFT`.
3. **Ação em caso de `ALERTA DOM DRIFT`:**
   - Leia o JSON mais recente em `wwwroot/debug/dom-drift/`.
   - Se o drift for na **busca de cards**, acione o runbook da skill `debug-linkedin-dom`.
   - Se o drift for no **modal / seletor de CV**, inspecione `EnsureAndGetEasyApplyModalAsync` e o bloco `hasDocSection` / `rawCards` em `Services/JobHunterService.cs`.
4. **Validação:**
   - `linkedin-health.ps1` executa com `exit code 0` e exibe o veredito consolidado (`SAUDAVEL` ou `ATENCAO - DOM DRIFT DETECTADO`).
