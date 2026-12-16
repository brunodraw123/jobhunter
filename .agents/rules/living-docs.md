# Rule: Documentação Viva (Living Documentation)

Mantenha a documentação do repositório sincronizada com o código para evitar *doc drift* — sem gerar ruído desnecessário.

## Quando revisar e atualizar a documentação

Após concluir e validar uma alteração de código (`dotnet build` e, quando existir, `dotnet test`), verifique se a mudança afetou **regras de negócio**, **fluxos do usuário**, **contratos/arquitetura** ou **configuração**. Se sim, atualize as seções impactadas seguindo o mapa abaixo:

| Área alterada no código | Documentos a conferir / atualizar |
|---|---|
| Filtros, triagem, senioridade, stack, PcD, seleção de CV ou modos (`Services/JobHunterService.cs`, futuro `JobFilterEngine` / `ResumeSelector`) | `docs/user/filtros-e-modos.md` e `docs/dev/arquitetura.md` |
| Super Filtros (`SUPER_PRESETS` / `SUPER_PRESETS_INT`), botões ou fluxos no painel (`wwwroot/index.html`) | `docs/user/guia-rapido.md` e `docs/user/filtros-e-modos.md` |
| Raspadores LinkedIn/Indeed, login ou diagnóstico 2FA | `docs/user/solucao-problemas.md`, `docs/dev/arquitetura.md` e `docs/dev/adr/001-automacao-playwright-sessao.md` |
| Endpoints HTTP ou DTOs (`Program.cs`, futuro `Endpoints/*.cs`) | O Swagger (`/swagger`) atualiza automaticamente ao compilar; atualize `docs/dev/arquitetura.md` se houver novo módulo/fluxo |
| Banco de dados e entidades (`Data/`, `Models/`) | Diagrama ER e seções de persistência em `docs/dev/arquitetura.md` |
| Integração com IA (`Services/DeepSeekService.cs`, futuro `Microsoft.Extensions.AI` / RAG / Evals) | `docs/dev/arquitetura.md` e `docs/dev/adr/002-triagem-hibrida-regras-e-llm.md` |
| Configuração, variáveis de ambiente ou perfil (`appsettings.json`, `candidate_profile.example.json`) | `docs/dev/setup-local.md` e `docs/user/guia-rapido.md` |
| Conclusão de itens de refatoração (SOLID, Clean Code, xUnit, MCP, Vite) | Marcar checkboxes concluídos em `docs/dev/roadmap-evolucao.md` |

## Quando criar um novo ADR

Se uma alteração introduzir uma **decisão arquitetural relevante** (ex.: troca de biblioteca de IA, migração para `BackgroundService + Channel<T>`, adoção de MCP Server, migração de front-end), proponha ou crie um novo registro curto em `docs/dev/adr/NNN-titulo-curto.md` e adicione-o ao manifesto em `Program.cs` (`/api/docs/manifest`).

## Freio anti-ruído (quando NÃO mexer na documentação)

- **Não** altere documentos para mudanças puramente internas que não mudam comportamento observável nem arquitetura (ex.: renomear variável local, ajustar espaçamento/CSS menor, corrigir typo interno ou ajustar mensagens de log sem impacto funcional).
- Mantenha sempre o idioma **Português (`PT-BR`)** nos documentos em `docs/` e `README.md`, com textos diretos e diagramas em **Mermaid** (nunca texto repetindo código linha a linha).
