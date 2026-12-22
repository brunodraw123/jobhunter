using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using JobHunterApp.Models;
using JobHunterApp.Services.AI;
using Xunit;

namespace JobHunterApp.Tests;

public class AnswerMemoryAndEvalsTests
{
    [Theory]
    [InlineData("Você possui experiência com Kubernetes?", "select", "select::voce possui experiencia com kubernetes")]
    [InlineData("  Do you require   any type of accessibility??* ", "select", "select::do you require any type of accessibility")]
    [InlineData("Pretensão Salarial (CLT) - R$", "text", "text::pretensao salarial clt r")]
    public void NormalizeQuestion_StripsAccentsPunctuationAndExtraSpaces(string input, string fieldType, string expected)
    {
        string result = AnswerMemoryService.NormalizeQuestion(input, fieldType);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("Do you require any type of accessibility for the selection process?", "I do not require any accessibility", true)]
    [InlineData("How many years of experience do you have with C#?", "4", true)]
    [InlineData("What is your English proficiency level?", "Intermediate", true)]
    [InlineData("Will you now or in the future require sponsorship for employment visa status?", "No", true)]
    [InlineData("Please provide your consent for the storage, processing, and use of your data", "CHECK", false)]
    [InlineData("Concordo com os termos de privacidade e LGPD", "CHECK", false)]
    [InlineData("If the previous answer is Yes, please share the name of these individuals", "N/A", false)]
    [InlineData("Why do you want to work at CI&T?", "Because...", false)]
    [InlineData("From", "Junho", false)]
    public void IsReusableQuestion_ClassifiesReusableVsVolatileQuestions(string question, string answer, bool expectedReusable)
    {
        bool actual = AnswerMemoryService.IsReusableQuestion(question, answer);
        Assert.Equal(expectedReusable, actual);
    }

    [Fact]
    public void IsReusableQuestion_RejectsLongDiscursiveAnswers()
    {
        string longEssay = new string('a', 300);
        Assert.False(AnswerMemoryService.IsReusableQuestion("Tell us about your backend architecture experience", longEssay));
    }

    // =========================================================================
    // SUÍTE DE EVALS DETERMINÍSTICOS DE IA (CENÁRIOS REAIS DE FORMULÁRIOS)
    // =========================================================================

    [Fact]
    public async Task Eval_RealWorldCiAndTMultiFieldPage_BatchContractAndGuardrails()
    {
        var profile = new CandidateProfile
        {
            DadosPessoais = new PersonalData { NomeCompleto = "Candidato Teste", Cidade = "Campinas", Pais = "Brasil" },
            TempoExperienciaAnos = new ExperienceYears { CSharp = 4, DotNet = 4, MongoDB = 1, Kubernetes = 0, React = 2 },
            RespostasPadrao = new DefaultAnswers { NivelIngles = "Intermediário", PossuiDeficiencia = "Não", PossuiPermissaoTrabalho = "Sim" },
            HistoricoProfissional = new WorkHistory { EmpresaAtual = "TechCorp Brasil" }
        };

        var fields = new List<FormFieldPrompt>
        {
            new() { Idx = 1, FieldType = "text", Label = "Confirm the name of the company where you work", Required = true },
            new() { Idx = 2, FieldType = "select", Label = "Do you require any type of accessibility for the selection process?", Required = true, Options = new() { "Image descriptions", "I do not require any accessibility" } },
            new() { Idx = 3, FieldType = "select", Label = "Do you have any relatives working at the company?", Required = true, Options = new() { "Yes", "No" } },
            new() { Idx = 4, FieldType = "select", Label = "Are you experienced with Kubernetes?", Required = true, Options = new() { "Yes", "No" } },
            new() { Idx = 5, FieldType = "select", Label = "Years of experience with MongoDB", Required = true, Options = new() { "0", "1", "4+" } },
            new() { Idx = 6, FieldType = "select", Label = "What is your level of confidence in English?", Required = true, Options = new() { "Basic", "Intermediate I", "Native or bilingual" } }
        };

        string simulatedModelOutput = """
        {
          "answers": [
            { "idx": 1, "action": "fill", "value": "TechCorp Brasil", "reason": "Empresa atual do perfil", "reusable": false },
            { "idx": 2, "action": "select", "value": "I do not require any accessibility", "reason": "Não necessita acessibilidade", "reusable": true },
            { "idx": 3, "action": "select", "value": "No", "reason": "Sem parentes na empresa", "reusable": true },
            { "idx": 4, "action": "select", "value": "No", "reason": "Kubernetes = 0 anos", "reusable": true },
            { "idx": 5, "action": "select", "value": "1", "reason": "MongoDB = 1 ano", "reusable": true },
            { "idx": 6, "action": "select", "value": "Intermediate I", "reason": "Inglês intermediário", "reusable": true }
          ]
        }
        """;

        var fake = new AiFormAssistantTests.FakeChatClient(simulatedModelOutput);
        var assistant = new AiFormAssistant(fake, "DeepSeek", "deepseek-chat");

        var answers = await assistant.AnswerFormBatchAsync(fields, "Developer .NET Master", profile);

        // Verifica que o prompt enviado ao modelo contém todas as guardrails críticas
        string sysPrompt = fake.LastMessages![0].Text ?? "";
        Assert.Contains("Kubernetes / K8s: 0", sysPrompt);
        Assert.Contains("MongoDB: 1", sysPrompt);
        Assert.Contains("Inglês: Intermediário", sysPrompt);
        Assert.Contains("TechCorp Brasil", sysPrompt);
        Assert.Contains("OMITA esse `idx`", sysPrompt);

        // Verifica 6/6 respostas estruturadas corretas
        Assert.Equal(6, answers.Count);
        Assert.Equal("TechCorp Brasil", answers[0].Value);
        Assert.Equal("I do not require any accessibility", answers[1].Value);
        Assert.Equal("No", answers[2].Value);
        Assert.Equal("No", answers[3].Value);
        Assert.Equal("1", answers[4].Value);
        Assert.Equal("Intermediate I", answers[5].Value);
    }

    [Fact]
    public async Task Eval_OptionalDiversityWithoutSafeOption_OmitsAnswerInsteadOfGuessing()
    {
        var fields = new List<FormFieldPrompt>
        {
            new()
            {
                Idx = 1,
                FieldType = "select",
                Label = "Which type of disability do you have? (Optional)",
                Required = false,
                Options = new() { "Visual", "Auditory", "Physical" }
            }
        };

        var fake = new AiFormAssistantTests.FakeChatClient("""{ "answers": [] }""");
        var assistant = new AiFormAssistant(fake);

        var answers = await assistant.AnswerFormBatchAsync(fields, ".NET Developer", new CandidateProfile());
        Assert.Empty(answers);
    }

    [Fact]
    public async Task Eval_MilestoneOneDatesAndTrinksRadio_ModalDiagnosticParsing()
    {
        string snapshotJson = """
        {
          "errors": ["Este campo é obrigatório"],
          "invalidFields": [
            { "idx": 5, "tag": "select", "label": "To Mês", "options": ["Mês", "Junho", "Julho"] },
            { "idx": 6, "tag": "select", "label": "To Ano", "options": ["Ano", "2023", "2024"] }
          ],
          "fields": [
            { "idx": 5, "tag": "select", "label": "To Mês" },
            { "idx": 6, "tag": "select", "label": "To Ano" },
            { "idx": 12, "tag": "button", "text": "Avançar" }
          ]
        }
        """;

        string simulatedRepair = """
        [
          { "action": "select", "idx": 5, "selector": "", "value": "Julho", "reason": "Mês de término" },
          { "action": "select", "idx": 6, "selector": "", "value": "2023", "reason": "Ano de término" },
          { "action": "click", "idx": 12, "selector": "", "value": "", "reason": "Avançar etapa" }
        ]
        """;

        var fake = new AiFormAssistantTests.FakeChatClient(simulatedRepair);
        var assistant = new AiFormAssistant(fake);

        var actions = await assistant.DiagnoseAndSolveModalAsync(snapshotJson, "Full-Stack Developer", new CandidateProfile());

        Assert.NotNull(actions);
        Assert.Equal(3, actions!.Count);
        Assert.All(actions, a => Assert.True(a.Idx.HasValue && a.Idx.Value > 0));
        Assert.Equal("Julho", actions[0].Value);
        Assert.Equal("2023", actions[1].Value);
        Assert.Equal("click", actions[2].Action);
    }
}
