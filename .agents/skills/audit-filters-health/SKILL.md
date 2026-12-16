---
name: audit-filters-health
description: >-
  Audits JobHunter AI search filter performance, scrape card counts, and discard reasons
  against SQL Server (JobHunterDb). Use when the user asks if filters are working well,
  why jobs are being discarded, why few jobs are appearing, or requests a filter health check.
---

# Audit Filters Health

Runbook para diagnosticar com evidências reais (SQL Server + logs) se os filtros de busca e triagem do **JobHunter AI** estão saudáveis.

## Pré-requisitos
- Instância local do SQL Server (`JobHunterDb`) acessível.
- Não altera nenhum dado no banco (consulta 100% somente leitura).

## Passos

1. **Executar o script de auditoria:**
   Rode o script auxiliar [audit-report.ps1](./scripts/audit-report.ps1) (aceita `-Days`, padrão `7`):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\.agents\skills\audit-filters-health\scripts\audit-report.ps1 -Days 7
   ```
2. **Inspecionar os sinais vitais retornados:**
   - **Média de `ResultsFound` em `JobSearchQueries`:**
     - Saudável no LinkedIn: `15` a `25` cartões por página.
     - **Alerta crítico (`<= 2` repetidamente):** provável mudança de layout/DOM ou sessão expirada — acione a skill `debug-linkedin-dom`.
   - **Distribuição de `RejectionReason` em `JobAuditLogs`:**
     - Identifique o principal motivo de descarte (ex.: `Vaga Externa`, `Senioridade`, `Filtro Obrigatório`, `Escopo`, `Já Processada`).
     - Verifique se há falsos positivos/negativos (ex.: vagas Pleno/Sênior descartadas por engano ou busca React bloqueada por regra de `.NET`).
   - **Conversão em `JobApplications`:**
     - Compare quantas vagas entraram com status `Capturada`, `Candidatada`, `Requer Revisão` e `Trancada`.
3. **Conferir logs recentes (se houver anomalia):**
   Leia as últimas 60 linhas de `wwwroot/logs/execution.log` para confirmar se houve erro de autenticação, saldo da IA (`HTTP 402`) ou timeout de navegação.
4. **Entregar o diagnóstico ao usuário:**
   Apresente um resumo objetivo com:
   - Números reais encontrados no período;
   - Status geral (*Saudável*, *Atenção* ou *Quebra de Raspador*);
   - Até 3 recomendações práticas de ajuste (ex.: mudar página, ajustar período, revisar preset ou atualizar seletor).

## Validação
- Confirme que o script retornou `exit code 0` e exibiu as 4 seções (`SEARCH QUERIES`, `DISCARD REASONS`, `APPLICATIONS SUMMARY`, `RECENT CAPTURED`) sem expor dados sensíveis ou credenciais.
