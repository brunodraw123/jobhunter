---
name: debug-failed-apply
description: >-
  Diagnoses failed or stuck Easy Apply / Indeed applications (status 'Requer Revisão')
  by combining SQL Server JobDiagnostics, execution.log excerpts, and automatic Failure
  Black-Box snapshots in wwwroot/debug/failures/. Use when the user asks why recent
  applications failed, got stuck in a modal, or asks to fix 'Requer Revisão' errors.
---

# Debug Failed Apply

Runbook rápido para diagnosticar e corrigir travamentos em formulários de candidatura (*Requer Revisão*) sem depender de prints manuais do usuário.

## Regras de Segurança
- Respeite `.agents/rules/privacy.md`: nunca commite `wwwroot/debug/` (já está no `.gitignore`) nem exponha dados pessoais nos commits.
- Nunca dispare `RealApply` sem autorização explícita do usuário; prefira validar compilações/testes com `dotnet test JobHunterApp.sln -c Release --nologo`.

## Passos

1. **Executar o coletor unificado de falhas:**
   Rode o script auxiliar [failure-report.ps1](./scripts/failure-report.ps1):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\.agents\skills\debug-failed-apply\scripts\failure-report.ps1 -Top 5
   ```
2. **Inspecionar a Caixa-Preta (`wwwroot/debug/failures/*.json`):**
   - Se existirem arquivos JSON listados pelo script, leia o mais recente da vaga afetada.
   - Verifique diretamente `modalSnapshot.errors`, `modalSnapshot.invalidFields` e `aiActions` para identificar:
     - Campo obrigatório vazio ou placeholder (`Mês`, `Ano`, `Selecionar`) não tratado pelo DOM Auto-Fill;
     - Radio/dropdown customizado (`role="combobox"` / `aria-invalid="true"`) ignorado;
     - Ação errada ou seletor incorreto gerado pelo DeepSeek Auto-Healing (conferir se `idx` foi preenchido);
     - Falso positivo do seletor de currículo ou botão de avanço incorreto.
   - Se necessário, abra também o `.png` correspondente em `wwwroot/debug/failures/`.
3. **Cruzar com `execution.log` e aplicar correção cirúrgica:**
   - Corrija a causa raiz em `Services/JobHunterService.cs` (ou futuro `FormAutofillEngine`) e/ou no prompt em `Services/DeepSeekService.cs`.
   - Sempre que possível, adicione um caso de teste em `JobHunterApp.Tests` se a correção tocar lógica pura.
4. **Validar build e testes (sem travar `dotnet watch` em execução):**
   ```powershell
   dotnet test JobHunterApp.sln -c Release --nologo
   ```
5. **Sincronizar Documentação Viva (`.agents/rules/living-docs.md`):**
   - Atualize `docs/user/solucao-problemas.md` ou `docs/dev/arquitetura.md` caso haja novo mecanismo ou comportamento relevante ao usuário/desenvolvedor.

## Validação
- `failure-report.ps1` executa com `exit code 0`.
- `dotnet test JobHunterApp.sln -c Release --nologo` passa com `0` erros e `100%` dos testes verdes.
