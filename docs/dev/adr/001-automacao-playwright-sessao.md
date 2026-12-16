# ADR 001 — Automação com Microsoft Playwright e Sessões Persistidas

- **Status:** Aceito
- **Data:** 2026-12-15
- **Contexto:** Necessidade de buscar, inspecionar e (opcionalmente) interagir com vagas em portais dinâmicos (LinkedIn e Indeed) que não disponibilizam API pública para busca/candidatura de usuários individuais.

---

## Decisão

Utilizar **Microsoft Playwright (.NET 8)** executando Chromium com:
1. **Persistência de sessão (`StorageState`)** em arquivos locais ignorados pelo Git (`linkedin_state.json` e `indeed_state.json`).
2. **Extração resiliente em duas camadas** para o LinkedIn: suporte primário ao novo layout SDUI (`/jobs/search-results/` via `div[role="button"][componentkey^="job-card-component-ref-"]`) e fallback para o layout clássico (`div.job-card-container`, `li[data-occludable-job-id]`).
3. **Execução visível (`Headless = false`)** como padrão para facilitar resolução humana de 2FA/verificações e inspeção visual.

---

## Alternativas Consideradas

- **Requisições HTTP diretas (`HttpClient` / scraping HTML estático):** descartada porque LinkedIn e Indeed são SPAs pesadamente renderizadas no cliente, com *lazy loading* / *occlusion rendering* e proteções anti-bot.
- **APIs oficiais de vagas:** restritas a parceiros corporativos/ATS e indisponíveis para candidatos finais.

---

## Consequências

- **Positivas:** funciona fielmente sobre o DOM real renderizado; permite scroll progressivo, validação da descrição completa ao vivo e captura de vídeo/prints de diagnóstico.
- **Negativas / Riscos:** sensível a mudanças de DOM nas plataformas (mitigado por estratégia de fallback + registro de `ResultsFound` em `JobSearchQueries` para detecção rápida de regressão).
- **Segurança:** arquivos `*_state.json` contêm cookies autenticados e **nunca** devem ser versionados (garantido no `.gitignore` e na rule `.agents/rules/privacy.md`).
