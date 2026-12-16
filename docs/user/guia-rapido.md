# Guia Rápido de Uso

Este guia mostra como preparar seu ambiente pessoal e executar sua primeira busca de vagas com segurança no **JobHunter AI**.

---

## 1. Preparação Inicial (feita apenas uma vez)

Antes de rodar sua primeira captura, verifique três itens locais (todos protegidos no `.gitignore` para nunca irem ao GitHub):

1. **Perfil do Candidato (`candidate_profile.json`):**
   - Copie o modelo `candidate_profile.example.json` para `candidate_profile.json` na raiz do projeto.
   - Preencha seus dados pessoais (nome, e-mail, telefone, cidade, LinkedIn), pretensão salarial (CLT/PJ), tempo de experiência por tecnologia e respostas padrão (ex.: permissão de trabalho, nível de inglês, PcD).
2. **Pasta de Currículos (`CVs/`):**
   - Coloque seus currículos `.docx` / `.pdf` dentro da pasta `CVs/` na raiz do projeto.
   - O sistema seleciona automaticamente o arquivo mais adequado conforme a stack detectada (`.NET Backend`, `.NET + React` ou `.NET + Angular`) e o idioma da vaga (`PT` ou `EN`).
3. **Chave da IA (`appsettings.Development.json`):**
   - Opcional, mas recomendada para preencher perguntas abertas ou destravar modais complexos. Configure a seção `DeepSeek:ApiKey` em `appsettings.Development.json`.

---

## 2. Login nas Plataformas (Sessão Salva)

O JobHunter reutiliza cookies salvos localmente para evitar logins repetidos:

- **LinkedIn (`linkedin_state.json`):** ao rodar a primeira busca, se a sessão não existir ou tiver expirado, uma janela visível do Chromium abre para você fazer login normalmente. Assim que autenticado, a sessão é salva automaticamente.
- **Indeed (`indeed_state.json`):** você pode usar o atalho `Fazer_Login_Indeed.bat` (ou rodar `dotnet run -- --login-indeed`). O navegador abre na tela de login; caso o Indeed envie código de 6 dígitos (2FA) por e-mail, basta digitar no navegador ou no campo de código do painel.

---

## 3. Executando sua Primeira Busca Segura

```mermaid
flowchart LR
    A["1. Escolher Plataforma\ne Escopo"] --> B["2. Selecionar Modo\nCaptureOnly"]
    B --> C["3. Escolher Super Filtro\nou Link Salvo"]
    C --> D["4. Iniciar Busca e\nAcompanhar Terminal"]
    D --> E["5. Revisar Vagas\nCapturadas e Auditoria"]
```

1. Abra o painel em **`http://localhost:5000`**.
2. Comece sempre pelo modo **`CaptureOnly` (Apenas Capturar)** — ele busca, aplica todos os filtros e grava as vagas aprovadas no painel **sem enviar nenhuma candidatura**.
3. Escolha um **Super Filtro** (ex.: *Super Filtro 2: Full Stack Amplo*) ou um **Link Direto Salvo**.
4. Defina o **Escopo** (*Nacional* ou *Internacional*), o **Período** (ex.: *Última semana*) e o **Limite** de vagas.
5. Clique em **Iniciar** e acompanhe o progresso em tempo real no terminal do painel.
6. Para interromper a qualquer instante, use o botão vermelho **STOP de Emergência**.

---

## 4. Gerenciando as Vagas Capturadas

Na tabela principal de candidaturas você pode:
- **Abrir o link direto** da vaga no LinkedIn/Indeed para revisar manualmente.
- **Alterar status em lote:** marcar vagas como `Trancada` (para o robô nunca mais capturá-la), `Requer Revisão` ou `Capturada`.
- **Reaplicar / Insistir individualmente ou em sequência** em vagas selecionadas quando decidir partir para candidaturas reais.
- **Consultar a aba de Auditoria:** ver exatamente por que cada vaga encontrada foi aprovada ou descartada.
