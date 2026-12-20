# Solução de Problemas (FAQ)

Respostas rápidas para os imprevistos mais comuns durante a operação do **JobHunter AI**.

---

## 1. Todas as buscas retornam `0` ou `1` cartão no LinkedIn
- **Causa mais comum:** o LinkedIn atualizou o layout/seletores da página de busca (por exemplo, a migração para `/jobs/search-results` com cartões SDUI) ou sua sessão em `linkedin_state.json` expirou.
- **Como confirmar:**
  1. Verifique no terminal do painel se aparece `✅ [SESSÃO ATIVA]`. Se não aparecer, faça login novamente na janela do Chromium.
  2. Verifique no **Histórico de Buscas** quantos cartões foram carregados por consulta e abra uma URL registrada diretamente no navegador para comparar.
  3. Se o navegador mostrar 20+ vagas e o robô registrar apenas `0` ou `1`, o DOM do LinkedIn mudou e os seletores em `ScrapeLinkedInLiveAsync` precisam ser inspecionados e atualizados.

---

## 2. O Indeed pediu código de 6 dígitos (2FA)
- **O que acontece:** o Indeed envia um código de verificação para o e-mail cadastrado em `candidate_profile.json`.
- **Como resolver:**
  - Quando o alerta âmbar aparecer no painel, digite os 6 números no campo de verificação e clique em enviar (ou digite diretamente na janela do Chromium aberta na tela).
  - Você também pode renovar a sessão manualmente rodando `Fazer_Login_Indeed.bat` (ou `dotnet run -- --login-indeed`).

---

## 3. Aviso de "Saldo Insuficiente" da DeepSeek (`HTTP 402`)
- **O que significa:** a chave configurada em `appsettings.Development.json` está sem créditos na plataforma DeepSeek.
- **Impacto:** o sistema **não trava** — ele registra um aviso no log e continua usando as heurísticas determinísticas locais para preencher formulários. Para reativar o apoio da IA em perguntas abertas e diagnóstico de modais, basta recarregar créditos em `platform.deepseek.com`.

---

## 4. Nenhuma vaga entra na fila mesmo carregando 25 cartões
- **Onde olhar:** abra a aba de **Auditoria** (ou baixe o log em `/api/audit-logs/export`).
- **Causas comuns:**
  - Todas as vagas da página 1 já foram registradas anteriormente no SQL Server (mude o campo **Página** para `2` ou `3`, ou ajuste o período de data).
  - As vagas encontradas são todas `Senior` puro ou de stacks incompatíveis (ex.: Java/PHP).
  - Escopo marcado como `National` filtrando vagas escritas em inglês (troque para `All` ou `International`).

---

## 5. Processo do Chromium travado em segundo plano
- Se o navegador ficar preso após um fechamento inesperado, execute o script `kill_playwright.ps1` na raiz do projeto ou clique em **STOP de Emergência** no painel antes de iniciar uma nova execução.

---

## 6. Erro ao conectar no SQL Server ao subir o app
- Confirme que a instância local do SQL Server está em execução e que a `ConnectionStrings:DefaultConnection` em `appsettings.json` aponta para o servidor correto (`Server=localhost;Database=JobHunterDb;Integrated Security=True;TrustServerCertificate=True;`).

---

## 7. Vaga ficou em `Requer Revisão` após travar em alguma etapa do modal
- Quando o **Modo Copiloto (60s)** expira sem avanço, o robô salva automaticamente uma **Caixa-Preta da falha** em `wwwroot/debug/failures/{jobId}_step{n}.json` (com erros, campos inválidos, ações da IA e um print `.png` — pasta ignorada pelo Git).
- Você pode concluir a vaga pelo link direto no painel ou pedir ao assistente para diagnosticar as últimas falhas usando a skill `debug-failed-apply` (sem precisar tirar prints manualmente).
