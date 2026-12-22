using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using JobHunterApp.Models;
using Microsoft.Extensions.AI;

namespace JobHunterApp.Services.AI;

/// <summary>
/// Implementação moderna baseada em Microsoft.Extensions.AI (IChatClient).
/// Suporta qualquer provedor compatível na nuvem (DeepSeek, OpenAI, Gemini) sem acoplamento HTTP manual.
/// </summary>
public class AiFormAssistant : IAiFormAssistant
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IChatClient? _chatClient;
    private bool _hasInsufficientBalanceLogged;

    public bool IsConfigured => _chatClient != null;
    public string ProviderName { get; }
    public string ModelName { get; }

    public AiFormAssistant(IChatClient? chatClient, string providerName = "DeepSeek", string modelName = "deepseek-chat")
    {
        _chatClient = chatClient;
        ProviderName = providerName;
        ModelName = modelName;
    }

    public async Task<string?> PickSelectOptionAsync(
        string question,
        List<string> options,
        string jobTitle,
        CandidateProfile profile,
        Action<string>? logCallback = null,
        CancellationToken ct = default)
    {
        if (!IsConfigured || options == null || options.Count == 0) return null;

        try
        {
            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, CandidatePromptBuilder.BuildSelectOptionSystemPrompt(profile)),
                new(ChatRole.User, $"Vaga: \"{jobTitle}\"\nPergunta: \"{question}\"\nOpções disponíveis:\n{string.Join("\n", options.Select((o, i) => $"{i + 1}. {o}"))}\n\nQual opção exata escolher?")
            };

            var response = await _chatClient!.GetResponseAsync(messages, new ChatOptions
            {
                Temperature = 0.1f,
                MaxOutputTokens = 80
            }, ct);

            string ans = CleanPlainAnswer(response.Text);
            if (string.IsNullOrWhiteSpace(ans)) return null;

            var exact = options.FirstOrDefault(o =>
                o.Equals(ans, StringComparison.OrdinalIgnoreCase) ||
                o.Contains(ans, StringComparison.OrdinalIgnoreCase) ||
                ans.Contains(o, StringComparison.OrdinalIgnoreCase));

            return exact ?? ans;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            HandleAiException(ex, "DROPDOWN", logCallback);
            return null;
        }
    }

    public async Task<string?> AnswerFormQuestionAsync(
        string question,
        string inputType,
        string jobTitle,
        CandidateProfile profile,
        Action<string>? logCallback = null,
        CancellationToken ct = default)
    {
        if (!IsConfigured) return null;

        try
        {
            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, CandidatePromptBuilder.BuildSingleQuestionSystemPrompt(profile)),
                new(ChatRole.User, $"Vaga: \"{jobTitle}\"\nPergunta do campo: \"{question}\"\nTipo de input: \"{inputType}\"\n\nQual é a resposta exata para este campo?")
            };

            var response = await _chatClient!.GetResponseAsync(messages, new ChatOptions
            {
                Temperature = 0.2f,
                MaxOutputTokens = 120
            }, ct);

            string ans = CleanPlainAnswer(response.Text);
            return string.IsNullOrWhiteSpace(ans) ? null : ans;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            HandleAiException(ex, "PERGUNTA", logCallback);
            return null;
        }
    }

    public async Task<List<FormFieldAnswer>> AnswerFormBatchAsync(
        List<FormFieldPrompt> fields,
        string jobTitle,
        CandidateProfile profile,
        Action<string>? logCallback = null,
        CancellationToken ct = default)
    {
        if (!IsConfigured || fields == null || fields.Count == 0)
            return new List<FormFieldAnswer>();

        try
        {
            string fieldsJson = JsonSerializer.Serialize(new
            {
                jobTitle,
                fields = fields.Select(f => new
                {
                    idx = f.Idx,
                    fieldType = f.FieldType,
                    label = f.Label,
                    required = f.Required,
                    options = f.Options
                })
            });

            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, CandidatePromptBuilder.BuildBatchFormSystemPrompt(profile)),
                new(ChatRole.User, $"Campos pendentes da etapa:\n{fieldsJson}\n\nRetorne o objeto JSON com o campo \"answers\":")
            };

            var response = await _chatClient!.GetResponseAsync(messages, new ChatOptions
            {
                Temperature = 0.1f,
                MaxOutputTokens = 1200,
                ResponseFormat = ChatResponseFormat.Json
            }, ct);

            return ParseBatchAnswers(response.Text, fields);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            HandleAiException(ex, "AI-FIRST LOTE", logCallback);
            return new List<FormFieldAnswer>();
        }
    }

    public async Task<List<FormAction>?> DiagnoseAndSolveModalAsync(
        string modalStructureJson,
        string jobTitle,
        CandidateProfile profile,
        Action<string>? logCallback = null,
        CancellationToken ct = default)
    {
        if (!IsConfigured) return null;

        try
        {
            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, CandidatePromptBuilder.BuildModalDiagnosticSystemPrompt(jobTitle, profile)),
                new(ChatRole.User, $"Estrutura do Modal do LinkedIn:\n{modalStructureJson}\n\nRetorne as ações em JSON para destravar e avançar o formulário:")
            };

            var response = await _chatClient!.GetResponseAsync(messages, new ChatOptions
            {
                Temperature = 0.1f,
                MaxOutputTokens = 2500
            }, ct);

            return ParseFormActions(response.Text);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            HandleAiException(ex, "DIAGNÓSTICO", logCallback);
            return null;
        }
    }

    public static List<FormFieldAnswer> ParseBatchAnswers(string? rawContent, IReadOnlyList<FormFieldPrompt> requestedFields)
    {
        string cleaned = StripMarkdownFences(rawContent);
        if (string.IsNullOrWhiteSpace(cleaned)) return new List<FormFieldAnswer>();

        List<FormFieldAnswer>? parsed = null;

        // 1. Tenta objeto { "answers": [...] }
        int firstObj = cleaned.IndexOf('{');
        int lastObj = cleaned.LastIndexOf('}');
        if (firstObj != -1 && lastObj > firstObj)
        {
            string objSlice = cleaned.Substring(firstObj, lastObj - firstObj + 1);
            try
            {
                var wrapper = JsonSerializer.Deserialize<FormBatchResponse>(objSlice, JsonOptions);
                if (wrapper?.Answers != null && wrapper.Answers.Count > 0)
                    parsed = wrapper.Answers;
            }
            catch { }
        }

        // 2. Fallback: array direto [...]
        if (parsed == null)
        {
            int firstArr = cleaned.IndexOf('[');
            int lastArr = cleaned.LastIndexOf(']');
            if (firstArr != -1 && lastArr > firstArr)
            {
                string arrSlice = cleaned.Substring(firstArr, lastArr - firstArr + 1);
                try
                {
                    parsed = JsonSerializer.Deserialize<List<FormFieldAnswer>>(arrSlice, JsonOptions);
                }
                catch { }
            }
        }

        if (parsed == null || parsed.Count == 0)
            return new List<FormFieldAnswer>();

        var fieldsByIdx = requestedFields.ToDictionary(f => f.Idx);
        var sanitized = new List<FormFieldAnswer>();

        foreach (var ans in parsed)
        {
            if (!fieldsByIdx.TryGetValue(ans.Idx, out var field)) continue;
            if (string.IsNullOrWhiteSpace(ans.Value)) continue;

            ans.Value = ans.Value.Trim();

            // Se for select/radio com lista de opções conhecida, tenta casar exatamente uma opção válida
            if ((field.FieldType == "select" || field.FieldType == "radio") && field.Options.Count > 0)
            {
                var matchedOpt = field.Options.FirstOrDefault(o => o.Equals(ans.Value, StringComparison.OrdinalIgnoreCase))
                    ?? field.Options.FirstOrDefault(o => o.Contains(ans.Value, StringComparison.OrdinalIgnoreCase) || ans.Value.Contains(o, StringComparison.OrdinalIgnoreCase));

                if (matchedOpt == null) continue; // Ignora opção alucinada fora da lista!
                ans.Value = matchedOpt;
            }

            if (string.IsNullOrWhiteSpace(ans.Action))
            {
                ans.Action = field.FieldType switch
                {
                    "select" => "select",
                    "radio" or "checkbox" => "click",
                    _ => "fill"
                };
            }

            sanitized.Add(ans);
        }

        return sanitized;
    }

    public static List<FormAction>? ParseFormActions(string? rawContent)
    {
        string cleaned = StripMarkdownFences(rawContent);
        if (string.IsNullOrWhiteSpace(cleaned)) return null;

        // Suporta tanto array direto [...] quanto objeto { "actions": [...] }
        int firstArr = cleaned.IndexOf('[');
        int lastArr = cleaned.LastIndexOf(']');
        if (firstArr != -1 && lastArr > firstArr)
        {
            string arrSlice = cleaned.Substring(firstArr, lastArr - firstArr + 1);
            return JsonSerializer.Deserialize<List<FormAction>>(arrSlice, JsonOptions);
        }

        return null;
    }

    private static string CleanPlainAnswer(string? text)
    {
        return (text ?? "").Trim().Trim('"', '\'');
    }

    private static string StripMarkdownFences(string? raw)
    {
        string text = (raw ?? "").Trim();
        if (text.StartsWith("```json", StringComparison.OrdinalIgnoreCase))
            text = text.Substring(7);
        else if (text.StartsWith("```"))
            text = text.Substring(3);

        if (text.EndsWith("```"))
            text = text.Substring(0, text.Length - 3);

        return text.Trim();
    }

    private void HandleAiException(Exception ex, string context, Action<string>? logCallback)
    {
        string msg = ex.Message ?? "";
        if (msg.Contains("Insufficient Balance", StringComparison.OrdinalIgnoreCase) ||
            msg.Contains("402", StringComparison.OrdinalIgnoreCase))
        {
            if (!_hasInsufficientBalanceLogged)
            {
                _hasInsufficientBalanceLogged = true;
                logCallback?.Invoke($"⚠️ [{ProviderName.ToUpperInvariant()}] Conta com saldo pendente (HTTP 402). Prosseguindo com memória local e heurísticas.");
            }
            return;
        }

        logCallback?.Invoke($"[AVISO IA {context}] {msg}");
    }
}
