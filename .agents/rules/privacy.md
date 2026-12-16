# Rule: Privacidade, Segredos e Execução Segura

Proteja sempre credenciais, dados pessoais e a conta real do usuário ao trabalhar neste repositório.

## 1. Zero segredos e dados pessoais em arquivos versionados
- **Nunca** escreva chaves de API (`sk-...`), tokens, senhas, e-mail pessoal, telefone, URL de perfil pessoal, pretensão salarial ou caminhos absolutos com nome de usuário (`C:\Users\...`) em código-fonte, documentação ou testes versionados.
- Segredos locais pertencem exclusivamente a `appsettings.Development.json` (ignorado pelo Git).
- Dados pessoais do candidato pertencem exclusivamente a `candidate_profile.json` e `CVs/` (ignorados pelo Git); use `candidate_profile.example.json` apenas com placeholders genéricos.
- Sessões autenticadas (`linkedin_state.json`, `indeed_state.json`, `*_state.json`) **nunca** devem ser commitadas nem exibidas em logs/respostas.

## 2. Verificação obrigatória antes de `git commit` / `git push`
- Conferir `git status` para garantir que nenhum arquivo sensível ou temporário (`CVs/`, `*_state.json`, `candidate_profile.json`, `appsettings.Development.json`, prints `*_debug.png`) esteja staged.
- Varrer o diff staged garantindo ausência de chaves de API ou dados pessoais reais.

## 3. Execução segura da automação em testes
- Durante testes e validações técnicas, dispare o motor **sempre** no modo `CaptureOnly` (ou `Simulation`).
- **Nunca** execute o modo `RealApply` (submissão real de candidaturas) sem pedido explícito e direto do usuário.
