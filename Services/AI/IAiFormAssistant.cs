using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using JobHunterApp.Models;

namespace JobHunterApp.Services.AI;

/// <summary>
/// Contrato de alto nível (DIP) para assistência de IA em formulários de candidatura.
/// Desacoplado de provedores específicos via Microsoft.Extensions.AI (IChatClient).
/// </summary>
public interface IAiFormAssistant
{
    bool IsConfigured { get; }
    string ProviderName { get; }
    string ModelName { get; }

    Task<string?> PickSelectOptionAsync(
        string question,
        List<string> options,
        string jobTitle,
        CandidateProfile profile,
        Action<string>? logCallback = null,
        CancellationToken ct = default);

    Task<string?> AnswerFormQuestionAsync(
        string question,
        string inputType,
        string jobTitle,
        CandidateProfile profile,
        Action<string>? logCallback = null,
        CancellationToken ct = default);

    /// <summary>
    /// Modo AI-First por etapa: recebe todos os campos ainda não respondidos de uma tela
    /// e retorna as respostas estruturadas em uma única chamada JSON ao LLM.
    /// </summary>
    Task<List<FormFieldAnswer>> AnswerFormBatchAsync(
        List<FormFieldPrompt> fields,
        string jobTitle,
        CandidateProfile profile,
        Action<string>? logCallback = null,
        CancellationToken ct = default);

    /// <summary>
    /// Auto-Healing de emergência quando a etapa não avança após validação do LinkedIn.
    /// </summary>
    Task<List<FormAction>?> DiagnoseAndSolveModalAsync(
        string modalStructureJson,
        string jobTitle,
        CandidateProfile profile,
        Action<string>? logCallback = null,
        CancellationToken ct = default);
}

public class FormAction
{
    public string Action { get; set; } = "fill"; // "fill", "click", "select"
    public int? Idx { get; set; }
    public string Selector { get; set; } = "";
    public string Value { get; set; } = "";
    public string Reason { get; set; } = "";
}

public class FormFieldPrompt
{
    public int Idx { get; set; }
    public string FieldType { get; set; } = "text"; // "text", "number", "textarea", "select", "radio", "checkbox"
    public string Label { get; set; } = "";
    public bool Required { get; set; }
    public List<string> Options { get; set; } = new();
}

public class FormFieldAnswer
{
    public int Idx { get; set; }
    public string Action { get; set; } = "fill"; // "fill", "select", "click"
    public string Value { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool Reusable { get; set; } = true;
}

public class FormBatchResponse
{
    public List<FormFieldAnswer> Answers { get; set; } = new();
}
