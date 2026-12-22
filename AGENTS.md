# Diretrizes do Workspace — JobHunter AI

Este projeto segue **Docs-as-Code** (documentação viva em `docs/` + portal `/docs` + Swagger `/swagger`) e evolução incremental guiada por **SOLID**, **Clean Code** e testes automatizados.

## Regras Ativas do Repositório

Consulte e aplique sempre as regras detalhadas em:
- `.agents/rules/privacy.md` — privacidade, isolamento de segredos/PII, checklist pré-commit e uso obrigatório de `CaptureOnly` em testes.
- `.agents/rules/living-docs.md` — sincronização de documentação viva (`docs/user/`, `docs/dev/`, ADRs e `docs/dev/roadmap-evolucao.md`) após mudanças validadas que alterem regras de negócio, fluxos ou arquitetura.
- `.agents/rules/git-commits.md` — checklist pré-commit, formato Conventional Commits e verificação pós-push.

## Skills do Repositório (sob demanda)

Procedimentos multi-etapas reutilizáveis disponíveis em `.agents/skills/`:
- `audit-filters-health` — auditoria de saúde dos filtros e raspagem no SQL Server (`scripts/audit-report.ps1`).
- `check-linkedin-health` — canário preventivo de layout / detecção de *DOM Drift* do LinkedIn (busca SDUI, isolamento do modal, seletor de CV e *Answer Memory* via `scripts/linkedin-health.ps1`).
- `debug-linkedin-dom` — runbook de inspeção Playwright quando o LinkedIn altera seletores/DOM.
- `debug-failed-apply` — diagnóstico rápido de falhas em formulários (`Requer Revisão`) cruzando SQL Server, `execution.log` e Caixa-Preta (`scripts/failure-report.ps1`).
- `solid-refactor-step` — roteiro incremental de refatoração SOLID/Clean Code com xUnit e atualização de docs.

## Comandos Rápidos do Workspace (Atalhos do Usuário)
| Frase rápida | Ação esperada |
|---|---|
| `"sobe na develop"` / `"faz o commit"` | Roda checklist pré-commit (`dotnet test -c Release` + varredura de privacidade), commita e faz push na branch `develop`. |
| `"promove pra main"` | Faz merge validado de `develop` em `main`, envia `origin/main` (acionando GitHub Actions CI) e volta para `develop`. |
| `"diagnostica as últimas falhas"` | Executa a skill `debug-failed-apply` (`scripts/failure-report.ps1` + Caixa-Preta + `execution.log`). |
| `"checa a saúde do layout"` | Executa a skill `check-linkedin-health` (`scripts/linkedin-health.ps1`, 100% somente-leitura). |
| `"audita os filtros"` | Executa a skill `audit-filters-health` (`scripts/audit-report.ps1` no SQL Server). |

## Diretriz de Evolução Arquitetural
- Evite adicionar novas regras de negócio diretamente à classe monolítica `Services/JobHunterService.cs`; prefira extrair ou criar serviços coesos seguindo o plano em `docs/dev/roadmap-evolucao.md`.
- Sempre valide alterações de código com `dotnet build` (e `dotnet test` assim que a suíte xUnit for criada) antes de concluir.
