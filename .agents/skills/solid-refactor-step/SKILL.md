---
name: solid-refactor-step
description: >-
  Executes a safe, incremental SOLID and Clean Code refactoring step out of monolithic
  files (such as JobHunterService.cs or Program.cs) with xUnit unit tests and zero
  regression. Use when the user asks to refactor a module, extract a service, apply
  SOLID/Clean Code, or work on a phase of docs/dev/roadmap-evolucao.md.
---

# SOLID Refactor Step

Procedimento incremental para refatorar o **JobHunter AI** aplicando **SOLID**, **Clean Code** e testes automatizados sem quebrar funcionalidades existentes.

## Passos

1. **Selecionar exatamente 1 responsabilidade coesa (SRP):**
   - Consulte `docs/dev/roadmap-evolucao.md` e escolha um único bloco bem delimitado (ex.: `JobFilterEngine`, `ResumeSelector`, `LinkedInScraper`, `HuntEndpoints`).
   - Evite misturar múltiplas extrações grandes no mesmo passo.
2. **Desenhar contratos limpos (DIP / ISP / OCP):**
   - Crie uma pasta por domínio em `Services/` (ex.: `Services/Filtering/`, `Services/Resume/`, `Services/Scraping/`).
   - Defina uma interface enxuta apenas quando houver real benefício de substituição/teste (ex.: `IJobPlatformScraper`, `IAiFormAssistant`), mantendo métodos puros estáticos ou injetáveis sem acoplamento desnecessário.
   - Aplique Clean Code: nomes claros, métodos curtos, zero dados pessoais hardcoded (respeitando `.agents/rules/privacy.md`).
3. **Criar ou expandir testes automatizados (`xUnit`):**
   - Se `JobHunterApp.Tests` ainda não existir, crie o projeto xUnit, adicione-o à solução `JobHunterApp.sln` e referencie `JobHunterApp.csproj`.
   - Escreva testes cobrindo caminhos felizes, bordas e regressões reais (ex.: `Pleno/Sênior`, `Senior` em Link Salvo, `React-only`, `PcD`, stacks incompatíveis, detecção de idioma EN vs. PT).
4. **Integrar com baixo risco (Strangler Fig):**
   - Registre o novo serviço na injeção de dependência em `Program.cs`.
   - Faça `JobHunterService.cs` delegar para o novo serviço, removendo a lógica duplicada antiga.
5. **Validar build e testes:**
   ```powershell
   dotnet build --nologo
   dotnet test --nologo
   ```
   - Ambos devem passar com `0` erros e `100%` dos testes verdes.
6. **Atualizar Documentação Viva (`.agents/rules/living-docs.md`):**
   - Marque o checkbox concluído em `docs/dev/roadmap-evolucao.md`.
   - Atualize a tabela de módulos e diagramas em `docs/dev/arquitetura.md` (e crie um ADR em `docs/dev/adr/` se houver decisão arquitetural nova).

## Validação
- `dotnet build` e `dotnet test` concluem com `exit code 0`.
- Nenhuma regra de negócio existente foi alterada sem pedido explícito do usuário.
- `docs/dev/roadmap-evolucao.md` e `docs/dev/arquitetura.md` refletem exatamente a nova estrutura.
