# Rule: Padrão de Commits, Git Flow e Push no Git

Siga este padrão sempre que o usuário solicitar commits, envio (`push`) ou promoção de branch para o GitHub.

## 1. Fluxo de Branches (Git Flow Simplificado)
- **`main` (Produção / Estável):** recebe apenas código testado e validado ao vivo (via promoção/merge a partir de `develop` ou Pull Request com CI verde).
- **`develop` (Desenvolvimento / Dia a dia):** branch padrão de trabalho onde entram novos marcos, refatorações e correções.
- **GitHub Actions CI (`.github/workflows/ci.yml`):** executa `dotnet build` e `dotnet test` em `Release` automaticamente a cada push/PR em `develop` e `main`.

### Comandos rápidos reconhecidos do usuário
- **`"sobe na develop"` / `"faz o commit"`:** garante que está na branch `develop`, executa o checklist pré-commit abaixo, cria o commit em Conventional Commits e faz `git push origin develop`.
- **`"promove pra main"`:** verifica árvore limpa e testes verdes em `develop`, faz merge (preferencialmente `--no-ff` ou via Pull Request) de `develop` para `main`, executa `git push origin main` e retorna o working tree para `develop`.

## 2. Checklist obrigatório antes de commitar
1. **Build / Testes verdes:** garanta que `dotnet test JobHunterApp.sln -c Release --nologo` passa com `0` erros e `100%` dos testes verdes antes do commit.
2. **Revisão de privacidade (ver `.agents/rules/privacy.md`):**
   - Conferir `git status --short` para garantir que nenhum arquivo sensível ou ignorado (`appsettings.Development.json`, `candidate_profile.json`, `CVs/`, `*_state.json`, prints `*_debug.png`, `step_*.png`, `wwwroot/debug/`, logs) está staged.
   - Varrer `git diff --cached` procurando chaves (`sk-`), senhas ou dados pessoais reais.
3. **Documentação sincronizada (ver `.agents/rules/living-docs.md`):** se o commit alterar regras de negócio, fluxos ou arquitetura, inclua as atualizações de `docs/` no mesmo commit (ou commit imediatamente associado).

## 3. Formato das mensagens de commit
- Use **Conventional Commits** claros, concisos e no imperativo (linha de título com até ~72 caracteres):
  - `feat:` nova funcionalidade (ex.: `feat: adopt Microsoft.Extensions.AI and Answer Memory`)
  - `fix:` correção de bug (ex.: `fix: support LinkedIn SDUI modal and CV picker`)
  - `docs:` criação ou atualização de documentação (ex.: `docs: add ADR 003 for AI-First engine`)
  - `refactor:` refatoração sem mudança de comportamento externo (ex.: `refactor: extract ResumeSelector`)
  - `test:` adição ou ajuste de testes automatizados
  - `ci:` ajustes em pipelines de CI/CD (`.github/workflows/`)
  - `chore:` manutenção, dependências, configs, `.gitignore` ou rules
- Prefira **commits atômicos e coesos** (evitar misturar assuntos completamente não relacionados).

## 4. Pós-push
- Após `git push`, confirme com `git log -n 2 --oneline` e reporte ao usuário o hash curto, a branch, o status da varredura de privacidade e o resumo exato dos arquivos enviados.
