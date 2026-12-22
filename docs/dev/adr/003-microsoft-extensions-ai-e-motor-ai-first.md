# ADR 003 — Adoção de `Microsoft.Extensions.AI`, Motor *AI-First* e Memória de Respostas

- **Status:** Aceita
- **Data:** 2026-12-21
- **Contexto:** Marco 8 (Fase 3 do Roadmap de Evolução)

---

## Contexto

Anteriormente, a integração com LLM ficava concentrada na classe `Services/DeepSeekService.cs`, acoplada diretamente ao protocolo HTTP da DeepSeek (`HttpClient`, headers manuais, parsing por `JsonDocument` e `IndexOf('[')`) e com trechos de perfil hardcoded nos prompts.

Além disso, o preenchimento de formulários operava no modelo **Heurística-First com chute**:
- Qualquer pergunta customizada não prevista em `if/else` recebia um chute genérico (`'Sim'` em textos ou a primeira opção `validOptions[0]` em dropdowns).
- A IA só era chamada como freio de emergência (Auto-Healing), *depois* que a tela travava ou avançava com resposta imprecisa.

---

## Decisão

1. **Abstração oficial via `Microsoft.Extensions.AI` (`IChatClient`):**
   - Introduzida a interface `IAiFormAssistant` e a implementação `AiFormAssistant` sobre `Microsoft.Extensions.AI.IChatClient` (pacotes `Microsoft.Extensions.AI` e `Microsoft.Extensions.AI.OpenAI`).
   - A instância de `IChatClient` é configurada na nuvem via `appsettings` (`Ai:*` com fallback para `DeepSeek:*`), mantendo **zero dependência de modelos locais (Ollama)** e permitindo trocar entre DeepSeek, OpenAI ou Gemini (endpoint compatível) sem alterar o código de domínio.
2. **Prompts 100% dinâmicos (`CandidatePromptBuilder`):**
   - Toda a construção de prompts foi isolada em `Services/AI/CandidatePromptBuilder.cs`, alimentada exclusivamente pelo `CandidateProfile` carregado do `candidate_profile.json` local.
3. **Estratégia *AI-First* em 1 lote estruturado por etapa (`AnswerFormBatchAsync`):**
   - O `DOM AUTO-FILL` mantém regras determinísticas apenas para campos objetivos (telefone, e-mail, cidade, LinkedIn, pretensão, CV, datas, consentimento LGPD e perguntas conhecidas).
   - Campos customizados/desconhecidos não recebem mais chute: são marcados com `data-ea-batch-idx` e resolvidos primeiro pela **Memória de Respostas** e, os inéditos, enviados juntos em **1 única chamada JSON estruturada** (`ChatResponseFormat.Json`) ao `IChatClient`.
4. **Memória de Respostas persistente (`AnswerMemoryService` + tabela `LearnedAnswers`):**
   - Perguntas genéricas reutilizáveis respondidas com sucesso são normalizadas (`fieldType::texto_ascii`) e gravadas na tabela `LearnedAnswers` no SQL Server (com cache em memória para consultas em `0 ms` e custo `\$0`).
   - Perguntas voláteis/nominais por empresa (LGPD, termos, indicações, datas de experiência e cartas longas) são filtradas automaticamente para não contaminar futuras candidaturas.

---

## Consequências

### Positivas
- **Desacoplamento real (DIP):** `JobHunterService` depende apenas de `IAiFormAssistant` e `IAnswerMemoryService`, permitindo testar 100% da camada de IA offline com um `IChatClient` fake em xUnit.
- **Maior assertividade em formulários longos:** reduz drasticamente a necessidade de adicionar novos `if/else` a cada empresa diferente.
- **Menor latência e custo progressivo:** a cada candidatura, a tabela `LearnedAnswers` absorve perguntas recorrentes e elimina chamadas repetidas à API.
- **Gestão transparente via API:** endpoints `GET /api/ai/status`, `GET /api/ai/memory` e `DELETE /api/ai/memory/{id}` documentados automaticamente no Swagger.

### Trade-offs
- Em páginas com muitas perguntas customizadas inéditas, há 1 chamada extra de ~1 segundo ao LLM antes do primeiro clique em *Avançar* (compensada por evitar ciclos de erro + Auto-Healing de 6–10s).
- Respostas incorretas memorizadas precisam poder ser removidas manualmente (mitigado pelo endpoint `DELETE /api/ai/memory/{id}`).
