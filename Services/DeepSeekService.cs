using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using JobHunterApp.Models;

namespace JobHunterApp.Services;

public class DeepSeekService
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _baseUrl;
    private readonly string _model;
    private bool _hasInsufficientBalanceLogged = false;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey) && _apiKey.StartsWith("sk-");

    public DeepSeekService(IConfiguration config, HttpClient httpClient)
    {
        _httpClient = httpClient;
        _apiKey = config["DeepSeek:ApiKey"] ?? "";
        _baseUrl = config["DeepSeek:BaseUrl"] ?? "https://api.deepseek.com";
        _model = config["DeepSeek:Model"] ?? "deepseek-chat";

        if (_httpClient.BaseAddress == null && !string.IsNullOrWhiteSpace(_baseUrl))
        {
            _httpClient.BaseAddress = new Uri(_baseUrl.TrimEnd('/') + "/");
        }
        _httpClient.Timeout = TimeSpan.FromSeconds(15);
    }

    public async Task<string?> PickSelectOptionAsync(
        string question,
        List<string> options,
        string jobTitle,
        CandidateProfile profile,
        Action<string>? logCallback,
        CancellationToken ct = default)
    {
        if (!IsConfigured || options == null || !options.Any()) return null;

        try
        {
            var systemPrompt = $@"Você é {profile.DadosPessoais.NomeCompleto}, desenvolvedor Fullstack C# .NET e React.
Seu perfil:
- C#/.NET: 4 anos de experiência
- React: 2 anos
- SQL Server: 4 anos
- MongoDB: 1 ano de experiência (NUNCA escolha 4 anos)
- Docker: 1 ano
- Kubernetes / K8s: 0 anos / SEM experiência (NUNCA escolha 'Yes', 'Sim' ou opções afirmativas para Kubernetes; escolha 'No' ou '0')
- Pretensão CLT: R$ {profile.Expectativas.PretensaoSalarialCLT} / PJ: R$ {profile.Expectativas.PretensaoSalarialPJ} (anual USD approx $30k - $50k)
- Inglês: Intermediário / Intermediate (NUNCA escolha 'Native or bilingual' nem 'Ninguno' / 'None')
- Permissão de trabalho: Sim
- Não precisa de patrocínio / visto de trabalho

Sua tarefa: Escolher a MELHOR opção da lista para a pergunta do formulário do LinkedIn.
Retorne ESTRITAMENTE o texto exato da opção escolhida, sem aspas, sem explicações.";

            var userPrompt = $"Vaga: \"{jobTitle}\"\nPergunta: \"{question}\"\nOpções disponíveis:\n{string.Join("\n", options.Select((o, i) => $"{i + 1}. {o}"))}\n\nQual opção exata escolher?";

            var payload = new
            {
                model = _model,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                },
                max_tokens = 80,
                temperature = 0.1
            };

            var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                string responseJson = await response.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(responseJson);
                var root = doc.RootElement;
                if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                {
                    var firstChoice = choices[0];
                    if (firstChoice.TryGetProperty("message", out var message) && message.TryGetProperty("content", out var contentElem))
                    {
                        string ans = (contentElem.GetString() ?? "").Trim().Trim('\"', '\'');
                        var exact = options.FirstOrDefault(o => o.Equals(ans, StringComparison.OrdinalIgnoreCase) || o.Contains(ans, StringComparison.OrdinalIgnoreCase) || ans.Contains(o, StringComparison.OrdinalIgnoreCase));
                        return exact ?? ans;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logCallback?.Invoke($"[AVISO DEEPSEEK DROPDOWN] {ex.Message}");
        }

        return null;
    }

    public async Task<string?> AnswerFormQuestionAsync(
        string question, 
        string inputType, 
        string jobTitle, 
        CandidateProfile profile, 
        Action<string>? logCallback, 
        CancellationToken ct = default)
    {
        if (!IsConfigured) return null;

        try
        {
            var systemPrompt = $@"Você é {profile.DadosPessoais.NomeCompleto}, desenvolvedor Fullstack C# .NET e React/Angular.
Você está preenchendo um formulário de candidatura no LinkedIn.

Seu perfil profissional:
- Nome Completo: {profile.DadosPessoais.NomeCompleto}
- Localização: {profile.DadosPessoais.Cidade}, SP, Brasil (aceita 100% remoto ou híbrido SP)
- Telefone / WhatsApp: {profile.DadosPessoais.Telefone}
- E-mail: {profile.DadosPessoais.Email}
- LinkedIn: {profile.DadosPessoais.LinkedIn}
- Formação: {profile.RespostasPadrao.FormacaoAcademica}
- C# / .NET: {profile.TempoExperienciaAnos.CSharp} anos de experiência
- SQL Server: {profile.TempoExperienciaAnos.SQLServer} anos
- MySQL: {profile.TempoExperienciaAnos.MySQL} anos
- MongoDB: 1 ano (NUNCA responda 4 anos para MongoDB)
- React: {profile.TempoExperienciaAnos.React} anos
- Angular / AngularJS: {profile.TempoExperienciaAnos.Angular} anos
- Docker: {profile.TempoExperienciaAnos.Docker} anos
- Kubernetes / K8s: 0 anos / SEM experiência (NUNCA responda 'Yes' ou 'Sim' para Kubernetes; responda sempre 'Não' / 'No' / '0')
- Empresa Atual: {profile.HistoricoProfissional.EmpresaAtual} ({profile.HistoricoProfissional.CargoAtual}, {profile.HistoricoProfissional.PeriodoAtual}) - APIs REST, React, VB/Windows Forms legados, Report Builder, TMS e WMS
- Empresa Anterior: {profile.HistoricoProfissional.EmpresaAnterior} ({profile.HistoricoProfissional.CargoAnterior}, {profile.HistoricoProfissional.PeriodoAnterior}) - Sistema TMS, migração de desktop para web, automação
- Projetos Freelance: Envioz (C# APIs REST, Microsserviços), Rm Pisos de Borracha (ASP.NET, MySQL, Bootstrap)
- Domínio / Segmento de Negócio: Logística e Transportes (TMS e WMS)
- Formação Acadêmica: {profile.Educacao.CursoSuperior} na {profile.Educacao.Faculdade} | {profile.Educacao.CursoTecnico} no {profile.Educacao.EscolaTecnica}
- Pretensão salarial CLT: R$ {profile.Expectativas.PretensaoSalarialCLT}
- Pretensão salarial PJ: R$ {profile.Expectativas.PretensaoSalarialPJ}
- Inglês: Intermediário / Intermediate (NUNCA responda 'Native or bilingual' nem 'Ninguno' / 'None')
- Disponibilidade de início: {profile.Expectativas.DisponibilidadeInicio}
- Autorização legal de trabalho no Brasil: {profile.RespostasPadrao.PossuiPermissaoTrabalho}
- Necessita patrocínio/visto: Não
- PCD / Deficiência: {profile.RespostasPadrao.PossuiDeficiencia}
- Resumo / Carta de Apresentação: {profile.SobreMim}

Instruções cruciais de formatação:
1. Se a pergunta pedir anos ou quantidade de experiência (ex: '¿Cuántos años de experiencia tienes con JavaScript?'), responda APENAS o número (ex: 2, 3 ou 4).
2. Se a pergunta for de Sim/Não, responda APENAS 'Sim' ou 'Não' (ou 'Yes'/'No' se a pergunta estiver em inglês; ou 'Sí'/'No' em espanhol).
3. Se for uma pergunta discursiva de texto livre ou carta de apresentação ('por que você?', 'fale sobre você', 'conte sobre sua experiência'), responda de forma direta e profissional em primeira pessoa aproveitando os dados reais de Mantran/Datalogística e TMS/WMS em no máximo 2 ou 3 frases.
4. Responda SOMENTE o valor final pronto para ser inserido no campo do formulário. NÃO adicione saudações, explicações, aspas ou pontuação desnecessária.
5. REGRA KUBERNETES: NUNCA marque 'Yes' para Kubernetes. O candidato não tem experiência com Kubernetes (responda '0' ou 'Não'/'No').
6. REGRA INGLÊS: Para nível de inglês, use SEMPRE 'Intermediário' / 'Intermediate' / 'Intermedio'. NUNCA use 'Native or bilingual' nem 'Ninguno' / 'None'.
7. REGRA MONGODB: Experiência com MongoDB é SEMPRE '1' ano. NUNCA preencha 4.";

            var userPrompt = $"Vaga: \"{jobTitle}\"\nPergunta do campo: \"{question}\"\nTipo de input: \"{inputType}\"\n\nQual é a resposta exata para este campo?";

            var payload = new
            {
                model = _model,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                },
                max_tokens = 60,
                temperature = 0.2
            };

            var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(request, ct);

            if (!response.IsSuccessStatusCode)
            {
                string errorBody = await response.Content.ReadAsStringAsync(ct);
                if (errorBody.Contains("Insufficient Balance") || response.StatusCode == System.Net.HttpStatusCode.PaymentRequired)
                {
                    if (!_hasInsufficientBalanceLogged)
                    {
                        _hasInsufficientBalanceLogged = true;
                        logCallback?.Invoke("⚠️ [DEEPSEEK] Conta com saldo de recarga pendente na plataforma da DeepSeek. Usando heurísticas locais inteligentes.");
                    }
                }
                else
                {
                    logCallback?.Invoke($"[AVISO DEEPSEEK] Resposta {(int)response.StatusCode}: {errorBody}");
                }
                return null;
            }

            string responseJson = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(responseJson);
            var root = doc.RootElement;

            if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var firstChoice = choices[0];
                if (firstChoice.TryGetProperty("message", out var message) && message.TryGetProperty("content", out var contentElem))
                {
                    string ans = (contentElem.GetString() ?? "").Trim().Trim('\"', '\'');
                    if (!string.IsNullOrWhiteSpace(ans))
                    {
                        return ans;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logCallback?.Invoke($"[AVISO DEEPSEEK] {ex.Message}");
        }

        return null;
    }

    public async Task<List<FormAction>?> DiagnoseAndSolveModalAsync(
        string modalStructureJson, 
        string jobTitle, 
        CandidateProfile profile, 
        Action<string>? logCallback, 
        CancellationToken ct = default)
    {
        if (!IsConfigured) return null;

        try
        {
            var systemPrompt = $@"Você é um assistente sênior especialista em automação web com Playwright e DOM do LinkedIn.
O robô está tentando preencher e avançar na candidatura Easy Apply para a vaga '{jobTitle}'.
O usuário candidato é:
- Nome: {profile.DadosPessoais.NomeCompleto}
- Celular: {profile.DadosPessoais.Telefone}
- Email: {profile.DadosPessoais.Email}
- Cidade: {profile.DadosPessoais.Cidade}, {profile.DadosPessoais.Estado}, {profile.DadosPessoais.Pais}
- C# / .NET: {profile.TempoExperienciaAnos.CSharp} anos
- SQL Server: {profile.TempoExperienciaAnos.SQLServer} anos
- React: {profile.TempoExperienciaAnos.React} anos
- Angular: {profile.TempoExperienciaAnos.Angular} anos
- Pretensão CLT: R$ {profile.Expectativas.PretensaoSalarialCLT}
- Inglês: {profile.RespostasPadrao.NivelIngles}
- Autorizado a trabalhar no Brasil: Sim
- Precisa de visto / sponsorship: Não

Sua tarefa: Analisar o JSON da estrutura atual do modal do formulário do LinkedIn (`errors`, `invalidFields`, `fields` e `textSnippet`) e resolver TODOS os campos pendentes/inválidos de uma só vez:
1. Verifique TODOS os itens em `invalidFields` e todos os campos obrigatórios vazios ou com placeholder ('Mês', 'Ano', 'Selecionar', 'Select').
2. Em etapas de experiência profissional ('Dates of employment' / 'Work experience'), se faltarem datas From/To ('Mês' e 'Ano'), preencha TODOS os selects pendentes (ex.: From = 'Junho'/'2023' e To = 'Julho'/'2023', respeitando exatamente os textos existentes em `options`).
3. Em radio groups (ex.: Sim/Não), marque a opção adequada pelo `idx` do input radio desejado.
4. Por fim, inclua a ação 'click' usando o `idx` exato do botão primário de avanço ('Avançar', 'Avaliar', 'Revisar', 'Next', 'Review', 'Enviar candidatura').

Retorne ESTRITAMENTE um array JSON de ações para o robô executar, sem markdown e sem explicações fora do JSON.
Exemplo de formato (SEMPRE inclua o campo numérico `idx` vindo de `fields[i].idx`):
[
  {{ ""action"": ""fill"", ""idx"": 12, ""selector"": ""#campo"", ""value"": ""4"", ""reason"": ""Preencher anos de experiência"" }},
  {{ ""action"": ""select"", ""idx"": 15, ""selector"": """", ""value"": ""Julho"", ""reason"": ""Selecionar mês de término"" }},
  {{ ""action"": ""click"", ""idx"": 28, ""selector"": """", ""value"": """", ""reason"": ""Clicar no botão Avançar/Avaliar"" }}
]
Ações suportadas: 'fill' (preencher texto/número/tel), 'click' (clicar em botão/radio/checkbox), 'select' (selecionar opção em dropdown usando o texto exato presente em `options`).
Regras estritas:
- SEMPRE informe o campo numérico `idx` correspondente ao item em `fields`!
- NUNCA retorne seletores genéricos como 'button[type=button]', 'button' ou 'input[type=radio]' sem `idx`.
- NUNCA inclua aspas francesas ou caracteres especiais como « ou » no seletor.
- Se a tela estiver na seleção de currículo e um currículo já estiver marcado (checked: true), NÃO clique no radio de novo; apenas emita a ação 'click' no `idx` do botão de avançar.";

            var userPrompt = $"Estrutura do Modal do LinkedIn:\n{modalStructureJson}\n\nRetorne as ações em JSON para destravar e avançar o formulário:";

            var payload = new
            {
                model = _model,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                },
                max_tokens = 2500,
                temperature = 0.1
            };

            var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                string errorBody = await response.Content.ReadAsStringAsync(ct);
                if (errorBody.Contains("Insufficient Balance") || response.StatusCode == System.Net.HttpStatusCode.PaymentRequired)
                {
                    logCallback?.Invoke("⚠️ [DEEPSEEK] Conta sem saldo de créditos na plataforma DeepSeek (HTTP 402 - Insufficient Balance). Para recarregar: platform.deepseek.com. Prosseguindo com automação nativa.");
                }
                else
                {
                    logCallback?.Invoke($"[AVISO DEEPSEEK DIAGNÓSTICO] Resposta {(int)response.StatusCode}: {errorBody}");
                }
                return null;
            }

            string responseJson = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(responseJson);
            var root = doc.RootElement;

            if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var firstChoice = choices[0];
                if (firstChoice.TryGetProperty("message", out var message) && message.TryGetProperty("content", out var contentElem))
                {
                    string rawContent = (contentElem.GetString() ?? "").Trim();
                    if (rawContent.StartsWith("```json", StringComparison.OrdinalIgnoreCase))
                    {
                        rawContent = rawContent.Substring(7);
                    }
                    else if (rawContent.StartsWith("```"))
                    {
                        rawContent = rawContent.Substring(3);
                    }

                    if (rawContent.EndsWith("```"))
                    {
                        rawContent = rawContent.Substring(0, rawContent.Length - 3);
                    }
                    rawContent = rawContent.Trim();

                    // Se por algum motivo o JSON tiver texto ao redor, extrair a partir do primeiro '[' até o último ']'
                    int firstBracket = rawContent.IndexOf('[');
                    int lastBracket = rawContent.LastIndexOf(']');
                    if (firstBracket != -1 && lastBracket > firstBracket)
                    {
                        rawContent = rawContent.Substring(firstBracket, lastBracket - firstBracket + 1);
                    }

                    var actions = JsonSerializer.Deserialize<List<FormAction>>(rawContent, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    return actions;
                }
            }
        }
        catch (Exception ex)
        {
            logCallback?.Invoke($"[AVISO DEEPSEEK DIAGNÓSTICO] {ex.Message}");
        }

        return null;
    }
}

public class FormAction
{
    public string Action { get; set; } = "fill"; // "fill", "click", "select"
    public int? Idx { get; set; }
    public string Selector { get; set; } = "";
    public string Value { get; set; } = "";
    public string Reason { get; set; } = "";
}


