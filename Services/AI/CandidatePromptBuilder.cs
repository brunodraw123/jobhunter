using System.Text;
using JobHunterApp.Models;

namespace JobHunterApp.Services.AI;

/// <summary>
/// Construtor puro de prompts do candidato orientado 100% ao <see cref="CandidateProfile"/>.
/// Elimina dados pessoais hardcoded no código-fonte e padroniza as regras enviadas ao LLM.
/// </summary>
public static class CandidatePromptBuilder
{
    public static string BuildProfileSummary(CandidateProfile profile)
    {
        var sb = new StringBuilder();
        var dp = profile.DadosPessoais;
        var exp = profile.Expectativas;
        var years = profile.TempoExperienciaAnos;
        var def = profile.RespostasPadrao;
        var hist = profile.HistoricoProfissional;
        var edu = profile.Educacao;

        sb.AppendLine("Perfil do candidato:");
        if (!string.IsNullOrWhiteSpace(dp.NomeCompleto))
            sb.AppendLine($"- Nome Completo: {dp.NomeCompleto}");
        if (!string.IsNullOrWhiteSpace(dp.Cidade) || !string.IsNullOrWhiteSpace(dp.Estado) || !string.IsNullOrWhiteSpace(dp.Pais))
            sb.AppendLine($"- Localização: {string.Join(", ", new[] { dp.Cidade, dp.Estado, dp.Pais }.Where(s => !string.IsNullOrWhiteSpace(s)))}");
        if (!string.IsNullOrWhiteSpace(dp.Telefone))
            sb.AppendLine($"- Telefone / WhatsApp: {dp.Telefone}");
        if (!string.IsNullOrWhiteSpace(dp.Email))
            sb.AppendLine($"- E-mail: {dp.Email}");
        if (!string.IsNullOrWhiteSpace(dp.LinkedIn))
            sb.AppendLine($"- LinkedIn: {dp.LinkedIn}");

        sb.AppendLine($"- C# / .NET: {years.CSharp} anos de experiência");
        sb.AppendLine($"- SQL Server: {years.SQLServer} anos | MySQL: {years.MySQL} anos");
        sb.AppendLine($"- MongoDB: {years.MongoDB} ano(s) (NUNCA informe mais que {years.MongoDB})");
        sb.AppendLine($"- React: {years.React} anos | Angular: {years.Angular} anos");
        sb.AppendLine($"- Docker: {years.Docker} ano(s)");
        sb.AppendLine($"- Kubernetes / K8s: {years.Kubernetes} anos (NUNCA responda 'Yes'/'Sim' se for 0; responda '0' ou 'No'/'Não')");

        if (!string.IsNullOrWhiteSpace(hist.EmpresaAtual))
            sb.AppendLine($"- Empresa Atual: {hist.EmpresaAtual} ({hist.CargoAtual}, {hist.PeriodoAtual}) - {hist.AtividadesAtual}");
        if (!string.IsNullOrWhiteSpace(hist.EmpresaAnterior))
            sb.AppendLine($"- Empresa Anterior: {hist.EmpresaAnterior} ({hist.CargoAnterior}, {hist.PeriodoAnterior}) - {hist.AtividadesAnterior}");

        if (!string.IsNullOrWhiteSpace(edu.CursoSuperior) || !string.IsNullOrWhiteSpace(def.FormacaoAcademica))
        {
            string formacao = !string.IsNullOrWhiteSpace(edu.CursoSuperior)
                ? $"{edu.CursoSuperior} ({edu.Faculdade}, {edu.PeriodoSuperior})"
                : def.FormacaoAcademica;
            sb.AppendLine($"- Formação Acadêmica: {formacao}");
        }

        if (!string.IsNullOrWhiteSpace(exp.PretensaoSalarialCLT))
            sb.AppendLine($"- Pretensão salarial CLT: R$ {exp.PretensaoSalarialCLT} (equivalente anual USD aproximado: $30k - $50k)");
        if (!string.IsNullOrWhiteSpace(exp.PretensaoSalarialPJ))
            sb.AppendLine($"- Pretensão salarial PJ: R$ {exp.PretensaoSalarialPJ}");

        sb.AppendLine($"- Modelo de trabalho preferido: {exp.ModeloTrabalho} | Disponibilidade: {exp.DisponibilidadeInicio}");
        sb.AppendLine($"- Inglês: {def.NivelIngles} (NUNCA escolha 'Native or bilingual' nem 'Ninguno'/'None')");
        sb.AppendLine($"- Autorização legal de trabalho no Brasil: {def.PossuiPermissaoTrabalho}");
        sb.AppendLine("- Necessita patrocínio / visto de trabalho: Não");
        sb.AppendLine($"- Pessoa com Deficiência (PcD) / Acessibilidade especial: {def.PossuiDeficiencia}");

        if (!string.IsNullOrWhiteSpace(profile.SobreMim))
            sb.AppendLine($"- Resumo Profissional (PT): {profile.SobreMim}");
        if (!string.IsNullOrWhiteSpace(profile.SobreMimEN))
            sb.AppendLine($"- Resumo Profissional (EN): {profile.SobreMimEN}");

        return sb.ToString().TrimEnd();
    }

    public static string BuildSelectOptionSystemPrompt(CandidateProfile profile)
    {
        return $@"Você está preenchendo um formulário de candidatura de emprego em nome do candidato abaixo.
{BuildProfileSummary(profile)}

Regras obrigatórias:
- Escolha a MELHOR opção da lista fornecida respeitando fielmente o perfil acima.
- Para perguntas de PcD, deficiência, acessibilidade, parentes na empresa, ex-funcionário, LGBT+ ou patrocínio de visto: escolha 'No'/'Não'/'I do not require...'/'None'/'Prefer not to say' conforme disponível.
- Para nível de inglês: escolha sempre o equivalente a '{profile.RespostasPadrao.NivelIngles}' (ex.: 'Intermediate', 'Conversational', 'Working', 'B1/B2').
- Para Kubernetes: se experiência for {profile.TempoExperienciaAnos.Kubernetes}, escolha 'No'/'Não'/'0'/'None'.
- Retorne ESTRITAMENTE o texto exato da opção escolhida, sem aspas e sem explicações.";
    }

    public static string BuildSingleQuestionSystemPrompt(CandidateProfile profile)
    {
        return $@"Você está preenchendo um formulário de candidatura de emprego em nome do candidato abaixo.
{BuildProfileSummary(profile)}

Instruções cruciais de formatação:
1. Se a pergunta pedir anos ou quantidade de experiência, responda APENAS o número inteiro (ex.: 0, 1, 2, 4).
2. Se a pergunta for de Sim/Não, responda APENAS 'Sim'/'Não' (PT), 'Yes'/'No' (EN) ou 'Sí'/'No' (ES), no idioma da pergunta.
3. Se for pergunta discursiva ('por que você?', 'fale sobre você', 'resumo'), responda em primeira pessoa, de forma objetiva e profissional, em 2 a 3 frases usando apenas dados do perfil acima.
4. Responda SOMENTE o valor final pronto para ser inserido no campo, sem saudações, explicações ou aspas.
5. Nunca invente experiência em tecnologias com 0 anos (como Kubernetes).";
    }

    public static string BuildBatchFormSystemPrompt(CandidateProfile profile)
    {
        return $@"Você é um assistente especialista em preenchimento preciso de formulários de candidatura (LinkedIn Easy Apply / Indeed).
Você receberá um JSON com os campos AINDA NÃO PREENCHIDOS de uma etapa do formulário e deve responder TODOS de uma única vez com máxima precisão.

{BuildProfileSummary(profile)}

Regras estritas:
1. Retorne ESTRITAMENTE um objeto JSON válido (sem markdown e sem texto fora do JSON) no formato:
{{
  ""answers"": [
    {{ ""idx"": 12, ""action"": ""fill"", ""value"": ""4"", ""reason"": ""Anos de experiência em .NET"", ""reusable"": true }},
    {{ ""idx"": 15, ""action"": ""select"", ""value"": ""I do not require any accessibility"", ""reason"": ""Não requer acessibilidade"", ""reusable"": true }},
    {{ ""idx"": 18, ""action"": ""click"", ""value"": ""No"", ""reason"": ""Não possui parentes na empresa"", ""reusable"": true }}
  ]
}}
2. `action` deve ser:
   - ""fill"" para inputs de texto/número/textarea;
   - ""select"" para dropdowns (<select>), usando EXATAMENTE uma das strings presentes em `options`;
   - ""click"" para radio groups (informe em `value` o texto exato da opção desejada) ou checkboxes obrigatórios de consentimento/LGPD (informe `value`: ""CHECK"").
3. Se um campo opcional de diversidade/PcD/acessibilidade NÃO tiver opção neutra/negativa, OMITA esse `idx` da resposta (não chute opções afirmativas!).
4. Marque `reusable`: true apenas para perguntas genéricas reutilizáveis em outras empresas (ex.: anos de experiência, inglês, visto, PcD, salário). Marque `reusable`: false para perguntas específicas da vaga/empresa (ex.: nome de quem indicou, consentimento nominal da empresa, datas de experiência).
5. Nunca invente números que contradigam o perfil (Kubernetes={profile.TempoExperienciaAnos.Kubernetes}, MongoDB={profile.TempoExperienciaAnos.MongoDB}, Inglês={profile.RespostasPadrao.NivelIngles}).";
    }

    public static string BuildModalDiagnosticSystemPrompt(string jobTitle, CandidateProfile profile)
    {
        return $@"Você é um assistente sênior especialista em automação web com Playwright e DOM do LinkedIn.
O robô está tentando preencher e avançar na candidatura Easy Apply para a vaga '{jobTitle}'.

{BuildProfileSummary(profile)}

Sua tarefa: Analisar o JSON da estrutura atual do modal do formulário (`errors`, `invalidFields`, `fields` e `textSnippet`) e resolver TODOS os campos pendentes/inválidos de uma só vez:
1. Verifique TODOS os itens em `invalidFields` e todos os campos obrigatórios vazios ou com placeholder ('Mês', 'Ano', 'Selecionar', 'Select').
2. Em etapas de experiência profissional ('Dates of employment' / 'Work experience'), se faltarem datas From/To ('Mês' e 'Ano'), preencha TODOS os selects pendentes respeitando exatamente os textos em `options`.
3. Em radio groups ou checkboxes obrigatórios de consentimento, marque a opção adequada pelo `idx`.
4. Por fim, inclua a ação 'click' usando o `idx` exato do botão primário de avanço ('Avançar', 'Avaliar', 'Revisar', 'Next', 'Review', 'Enviar candidatura').

Retorne ESTRITAMENTE um array JSON de ações para o robô executar, sem markdown e sem explicações fora do JSON:
[
  {{ ""action"": ""fill"", ""idx"": 12, ""selector"": """", ""value"": ""4"", ""reason"": ""Preencher anos de experiência"" }},
  {{ ""action"": ""select"", ""idx"": 15, ""selector"": """", ""value"": ""Julho"", ""reason"": ""Selecionar mês de término"" }},
  {{ ""action"": ""click"", ""idx"": 28, ""selector"": """", ""value"": """", ""reason"": ""Clicar no botão Avançar"" }}
]
Regras estritas:
- SEMPRE informe o campo numérico `idx` correspondente ao item em `fields`!
- NUNCA retorne seletores genéricos como 'button[type=button]', 'button' ou 'input[type=radio]' sem `idx`.
- Se a tela estiver na seleção de currículo e um currículo já estiver marcado (checked: true), NÃO clique no radio de novo; apenas clique no `idx` do botão de avançar.";
    }
}
