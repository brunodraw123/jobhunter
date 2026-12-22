using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using JobHunterApp.Models;
using JobHunterApp.Services.AI;
using Microsoft.Extensions.AI;
using Xunit;

namespace JobHunterApp.Tests;

public class AiFormAssistantTests
{
    private static CandidateProfile CreateSampleProfile() => new()
    {
        DadosPessoais = new PersonalData
        {
            NomeCompleto = "Jane Doe",
            Email = "jane.doe@example.com",
            Telefone = "+55 11 99999-0000",
            Cidade = "Campinas",
            Estado = "SP",
            Pais = "Brasil",
            LinkedIn = "https://www.linkedin.com/in/janedoe"
        },
        Expectativas = new Expectations
        {
            PretensaoSalarialCLT = "6000",
            PretensaoSalarialPJ = "8000",
            DisponibilidadeInicio = "Imediata",
            ModeloTrabalho = "100% Remoto"
        },
        TempoExperienciaAnos = new ExperienceYears
        {
            CSharp = 4,
            DotNet = 4,
            SQLServer = 4,
            MySQL = 3,
            React = 2,
            Angular = 2,
            Docker = 1,
            MongoDB = 1,
            Kubernetes = 0
        },
        RespostasPadrao = new DefaultAnswers
        {
            PossuiPermissaoTrabalho = "Sim",
            PossuiDeficiencia = "Não",
            NivelIngles = "Intermediário",
            FormacaoAcademica = "Engenharia de Software"
        },
        HistoricoProfissional = new WorkHistory
        {
            EmpresaAtual = "Acme Software",
            CargoAtual = "Desenvolvedora Fullstack",
            PeriodoAtual = "2024 - Atual",
            AtividadesAtual = "APIs REST em .NET 8 e React"
        }
    };

    [Fact]
    public void IsConfigured_WhenChatClientIsNull_ReturnsFalse()
    {
        var assistant = new AiFormAssistant(null);
        Assert.False(assistant.IsConfigured);
    }

    [Fact]
    public void CandidatePromptBuilder_UsesProfileDynamically_WithoutHardcodedPersonalData()
    {
        var profile = CreateSampleProfile();
        string summary = CandidatePromptBuilder.BuildProfileSummary(profile);

        Assert.Contains("Jane Doe", summary);
        Assert.Contains("Acme Software", summary);
        Assert.Contains("Kubernetes / K8s: 0 anos", summary);
        Assert.Contains("MongoDB: 1 ano(s)", summary);
        Assert.Contains("Inglês: Intermediário", summary);
        Assert.DoesNotContain("Mantran", summary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Envioz", summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PickSelectOptionAsync_ReturnsExactOptionAndStripsQuotes()
    {
        var fake = new FakeChatClient("\"I do not require any accessibility\"");
        var assistant = new AiFormAssistant(fake, "TestProvider", "test-model");
        var options = new List<string>
        {
            "Image descriptions",
            "I do not require any accessibility",
            "Sign language interpreter"
        };

        var result = await assistant.PickSelectOptionAsync(
            "Do you require any type of accessibility?",
            options,
            ".NET Developer",
            CreateSampleProfile());

        Assert.Equal("I do not require any accessibility", result);
        Assert.Equal(1, fake.CallCount);
    }

    [Fact]
    public async Task AnswerFormQuestionAsync_ReturnsCleanedText()
    {
        var fake = new FakeChatClient("'0'");
        var assistant = new AiFormAssistant(fake);

        var result = await assistant.AnswerFormQuestionAsync(
            "How many years of Kubernetes experience do you have?",
            "number",
            ".NET Backend",
            CreateSampleProfile());

        Assert.Equal("0", result);
    }

    [Fact]
    public async Task AnswerFormBatchAsync_ParsesStructuredJsonAndFiltersHallucinatedOptions()
    {
        string llmJson = """
        ```json
        {
          "answers": [
            { "idx": 1, "action": "fill", "value": "Acme Software", "reason": "Empresa atual", "reusable": false },
            { "idx": 2, "action": "select", "value": "I do not require any accessibility", "reason": "Não PcD", "reusable": true },
            { "idx": 3, "action": "select", "value": "Opção Inventada Que Não Existe", "reason": "Alucinação", "reusable": true },
            { "idx": 99, "action": "fill", "value": "Campo inexistente", "reason": "Idx inválido", "reusable": false }
          ]
        }
        ```
        """;

        var fake = new FakeChatClient(llmJson);
        var assistant = new AiFormAssistant(fake);
        var fields = new List<FormFieldPrompt>
        {
            new() { Idx = 1, FieldType = "text", Label = "Confirm the name of the company where you work", Required = true },
            new() { Idx = 2, FieldType = "select", Label = "Do you require any type of accessibility?", Required = true, Options = new() { "Image descriptions", "I do not require any accessibility" } },
            new() { Idx = 3, FieldType = "select", Label = "Preferred shift", Required = true, Options = new() { "Morning", "Evening" } }
        };

        var answers = await assistant.AnswerFormBatchAsync(fields, ".NET Master", CreateSampleProfile());

        Assert.Equal(ChatResponseFormat.Json, fake.LastOptions?.ResponseFormat);
        Assert.Equal(2, answers.Count);
        Assert.Equal(1, answers[0].Idx);
        Assert.Equal("Acme Software", answers[0].Value);
        Assert.False(answers[0].Reusable);
        Assert.Equal(2, answers[1].Idx);
        Assert.Equal("I do not require any accessibility", answers[1].Value);
        Assert.True(answers[1].Reusable);
    }

    [Fact]
    public async Task DiagnoseAndSolveModalAsync_ExtractsJsonArrayEvenWithProseAndFences()
    {
        string raw = """
        Aqui estão as ações:
        ```json
        [
          { "action": "click", "idx": 1, "selector": "", "value": "", "reason": "Aceitar LGPD" },
          { "action": "click", "idx": 4, "selector": "", "value": "", "reason": "Avançar" }
        ]
        ```
        """;

        var fake = new FakeChatClient(raw);
        var assistant = new AiFormAssistant(fake);

        var actions = await assistant.DiagnoseAndSolveModalAsync("{}", ".NET Developer", CreateSampleProfile());

        Assert.NotNull(actions);
        Assert.Equal(2, actions!.Count);
        Assert.Equal(1, actions[0].Idx);
        Assert.Equal(4, actions[1].Idx);
    }

    [Fact]
    public async Task HandleAiException_LogsInsufficientBalance402OnlyOnce()
    {
        var fake = new FakeChatClient(throwOnCall: new InvalidOperationException("HTTP 402 Insufficient Balance"));
        var assistant = new AiFormAssistant(fake, "DeepSeek", "deepseek-chat");
        var logs = new List<string>();

        var r1 = await assistant.AnswerFormQuestionAsync("Pergunta 1", "text", ".NET", CreateSampleProfile(), logs.Add);
        var r2 = await assistant.AnswerFormQuestionAsync("Pergunta 2", "text", ".NET", CreateSampleProfile(), logs.Add);

        Assert.Null(r1);
        Assert.Null(r2);
        Assert.Single(logs);
        Assert.Contains("402", logs[0]);
    }

    internal sealed class FakeChatClient : IChatClient
    {
        private readonly string _reply;
        private readonly Exception? _throwOnCall;

        public int CallCount { get; private set; }
        public IList<ChatMessage>? LastMessages { get; private set; }
        public ChatOptions? LastOptions { get; private set; }

        public FakeChatClient(string reply = "", Exception? throwOnCall = null)
        {
            _reply = reply;
            _throwOnCall = throwOnCall;
        }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastMessages = messages.ToList();
            LastOptions = options;

            if (_throwOnCall != null)
                throw _throwOnCall;

            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, _reply)));
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
