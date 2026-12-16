# ADR 002 — Triagem Híbrida (Regras Determinísticas + LLM sob Demanda)

- **Status:** Aceito
- **Data:** 2026-12-15
- **Contexto:** Avaliar dezenas de vagas por página e preencher formulários variados de candidatura exige equilíbrio entre **precisão**, **velocidade**, **baixo custo de tokens** e **previsibilidade**.

---

## Decisão

Adotar uma **arquitetura híbrida em duas camadas**:
1. **Camada Determinística (C# — custo zero e latência < 5ms):** executa toda a triagem inicial (Easy Apply, elegibilidade PcD, senioridade aceitando `Pleno/Sênior`, stack obrigatória `.NET/C#` ou `React` no Super Filtro 4, idioma/escopo e deduplicação no SQL Server) e preenche campos conhecidos do formulário a partir de `candidate_profile.json`.
2. **Camada de IA (`DeepSeekService` — sob demanda):** acionada apenas quando há **ambiguidade real** — perguntas abertas, dropdowns fora do padrão ou modais travados que exigem análise estrutural do DOM para destravar.

---

## Alternativas Consideradas

- **Enviar 100% dos cartões e formulários para o LLM:** descartada pelo alto custo de tokens, maior latência por vaga e risco de decisões inconsistentes em regras rígidas (ex.: bloquear estágio, PcD ou vagas já aplicadas).
- **Apenas heurísticas fixas sem IA:** descartada porque formulários do LinkedIn/Indeed variam muito em idioma (PT/EN/ES) e perguntas customizadas de recrutadores.

---

## Consequências

- **Positivas:** custo mínimo de API; o sistema continua operando em modo degradado seguro caso a conta de IA fique sem saldo (`HTTP 402`); regras críticas são auditáveis e 100% testáveis com xUnit.
- **Evolução planejada:** migrar `DeepSeekService` para `Microsoft.Extensions.AI` com *Structured Outputs*, adicionar **Evals automatizadas** e complementar a triagem com **Match Semântico via Embeddings** (ver `docs/dev/roadmap-evolucao.md`).
