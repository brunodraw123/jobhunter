# Filtros, Modos de Execução e Regras de Negócio

Entender como os modos e filtros trabalham juntos evita que vagas boas sejam descartadas sem querer — e garante que você só receba oportunidades alinhadas ao seu perfil.

---

## 1. Modos de Execução

| Modo | O que faz | Quando usar |
|---|---|---|
| **`CaptureOnly`** | Faz busca ao vivo, aplica todos os filtros e salva vagas elegíveis com status `Capturada` (**não envia candidatura**). | **Uso recomendado no dia a dia** para montar sua fila e validar filtros novos. |
| **`RealApply`** | Além de capturar, abre a vaga, valida a descrição completa ao vivo, seleciona o CV e executa o fluxo de *Easy Apply*. | Quando seus filtros já estiverem calibrados e você quiser automatizar o envio com limite controlado. |
| **`Simulation`** | Usa lote fixo de teste sem submissão real. | Apenas para testes de interface e desenvolvimento offline. |

---

## 2. Como Funciona o Funil de Triagem

Cada vaga retornada pela busca passa por um funil sequencial. Toda rejeição é registrada na **Auditoria (`JobAuditLogs`)** com o motivo exato:

```mermaid
flowchart TD
    IN["Cartões extraídos da busca\n(até 25 por página)"] --> EA{"Possui Easy Apply\n(Candidatura simplificada)?"}
    EA -- Não --> D1["Descarta: Vaga Externa"]
    EA -- Sim --> PCD{"Vaga exclusiva PcD?\n(e perfil PcD = Não)"}
    PCD -- Sim --> D2["Descarta: Elegibilidade PcD"]
    PCD -- Não --> SEN{"Nível incompatível?\n(Estágio, Lead, Sênior puro*)"}
    SEN -- Sim --> D3["Descarta: Senioridade"]
    SEN -- Não --> TECH{"Stack incompatível no título?\n(Java, Python, PHP, etc.)"}
    TECH -- Sim --> D4["Descarta: Stack Incompatível"]
    TECH -- Não --> STACK{"Menciona .NET/C#\n(ou React no Super Filtro 4)\nou título genérico?"}
    STACK -- Não --> D5["Descarta: Fora da Stack"]
    STACK -- Sim --> SCOPE{"Idioma/Local compatível\ncom Escopo (Nacional/Int.)?"}
    SCOPE -- Não --> D6["Descarta: Escopo"]
    SCOPE -- Sim --> DEDUP{"Já registrada no banco?"}
    DEDUP -- Sim --> D7["Pula: Já no Banco"]
    DEDUP -- Não --> OK["Aprovada para Captura / Aplicação"]
```

*\*Exceções importantes nas regras:*
- **Vagas mistas `Pleno/Sênior` ou `Mid/Senior`:** são **aceitas** automaticamente, pois aceitam perfil Pleno.
- **Links Salvos com `senior` na URL:** quando você salva propositalmente um link de busca contendo `senior` (ex.: sugestões de qualificações do LinkedIn), o filtro libera vagas `Senior` mantendo bloqueio apenas para *Estágio*, *Intern*, *Tech Lead*, *Principal*, *Staff* e *Architect*.
- **Títulos genéricos** (ex.: *"Desenvolvedor Full Stack"*, *"Software Engineer"*): passam pela triagem inicial e têm a descrição completa validada ao vivo ao abrir a vaga.

---

## 3. Super Filtros Booleanos (Nacional × Internacional)

O painel oferece **4 presets booleanos** com versões separadas para **Nacional (Brasil)** e **Internacional (Global)**:

1. **Super Filtro 1 (Full Stack Estrito):** Full Stack + (`React` ou `Angular`) + (`.NET` / `C#`), excluindo estágios e stacks concorrentes (Java, Python, PHP, Ruby, React Native).
2. **Super Filtro 2 (Full Stack Amplo):** Full Stack + (`.NET` / `C#` / `React` / `Angular`), ideal para maior volume de vagas relevantes.
3. **Super Filtro 3 (`.NET` Backend Puro):** `.NET` / `C#` / `ASP.NET` + (`Backend`, `API`, `Microservices`).
4. **Super Filtro 4 (React Front-End):** `React` / `TypeScript` + `Front-End` — neste filtro, a trava obrigatória de `.NET / C#` é automaticamente flexibilizada para aceitar vagas puras de React Front-End.

> **Nota sobre trabalho remoto:** o filtro nativo de remoto do LinkedIn (`f_WT=2`) é aplicado automaticamente na URL — especialmente em buscas **Internacionais**, que usam exclusivamente termos em inglês (sem palavras em português nem `Campinas`).

---

## 4. Seleção Automática de Currículo

Para cada vaga aprovada, o motor linguístico analisa o texto (removendo ruídos da interface em português do LinkedIn) e escolhe o currículo ideal:
- **Idioma:** calcula pontuação `PT` vs. `EN` para decidir entre versão em Português ou sufixo `_EN`.
- **Stack:** escolhe entre `Fullstack_NET_React`, `Fullstack_NET_Angular` ou `NET_Backend`.

---

## 5. Como Conferir se os Filtros Estão Saudáveis

1. **Histórico de Buscas (`JobSearchQueries`):** verifique a coluna de resultados encontrados. Uma busca saudável no LinkedIn costuma retornar entre **15 e 25 cartões** por página. Se cair para `0` ou `1` repetidamente, consulte o guia de [Solução de Problemas](solucao-problemas.md).
2. **Auditoria (`JobAuditLogs`):** use os filtros de motivo de descarte para enxergar rapidamente se alguma regra está descartando vagas demais.
