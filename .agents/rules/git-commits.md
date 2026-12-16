# Rule: Padrão de Commits e Push no Git

Siga este padrão sempre que o usuário solicitar commits ou envio (`push`) para o GitHub.

## 1. Checklist obrigatório antes de commitar
1. **Build / Testes verdes:** garanta que `dotnet build` (e `dotnet test`, quando a suíte xUnit existir) passa com `0` erros antes do commit.
2. **Revisão de privacidade (ver `.agents/rules/privacy.md`):**
   - Conferir `git status --short` para garantir que nenhum arquivo sensível ou ignorado (`appsettings.Development.json`, `candidate_profile.json`, `CVs/`, `*_state.json`, prints `*_debug.png`, logs) está staged.
   - Varrer `git diff --cached` procurando chaves (`sk-`), senhas ou dados pessoais reais.
3. **Documentação sincronizada (ver `.agents/rules/living-docs.md`):** se o commit alterar regras de negócio, fluxos ou arquitetura, inclua as atualizações de `docs/` no mesmo commit (ou commit imediatamente associado).

## 2. Formato das mensagens de commit
- Use **Conventional Commits** claros, concisos e no imperativo (linha de título com até ~72 caracteres):
  - `feat:` nova funcionalidade (ex.: `feat: add live docs portal, Swagger OpenAPI, and workspace rules`)
  - `fix:` correção de bug (ex.: `fix: support LinkedIn SDUI job cards and align search filters`)
  - `docs:` criação ou atualização de documentação (ex.: `docs: add async and adaptive polling architecture section`)
  - `refactor:` refatoração sem mudança de comportamento externo (ex.: `refactor: extract JobFilterEngine from JobHunterService`)
  - `test:` adição ou ajuste de testes automatizados
  - `chore:` manutenção, dependências, configs, `.gitignore` ou rules
- Prefira **commits atômicos e coesos** (evitar misturar assuntos completamente não relacionados).

## 3. Pós-push
- Após `git push origin main`, confirme com `git log -n 2 --oneline` e reporte ao usuário o hash curto, a branch e o resumo exato dos arquivos enviados.
