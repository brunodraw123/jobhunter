using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using JobHunterApp.Data;
using JobHunterApp.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobHunterApp.Services.AI;

public class AnswerMemoryService : IAnswerMemoryService
{
    private static readonly Regex MultiSpaceRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex NonAlphaNumRegex = new(@"[^a-z0-9 ]", RegexOptions.Compiled);

    // Perguntas voláteis / específicas por empresa que NÃO devem ser memorizadas globalmente
    private static readonly string[] VolatilePatterns =
    {
        "consent", "consentimento", "privacy", "privacidade", "lgpd", "gdpr",
        "terms", "termos", "declare", "declaro", "data protection", "tratamento de dados",
        "dates of employment", "start date", "end date", "data de inicio", "data de termino",
        "referencia", "indicacao", "who referred", "quem indicou", "name of these individuals",
        "cover letter", "carta de apresentacao", "why do you want to work at", "por que voce quer trabalhar"
    };

    private static readonly HashSet<string> VolatileExactTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "from", "to", "mes", "ano", "month", "year", "from mes", "from ano", "to mes", "to ano", "from month", "from year", "to month", "to year"
    };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConcurrentDictionary<string, LearnedAnswer> _cache = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _cacheLoaded;

    public AnswerMemoryService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public static string NormalizeQuestion(string? rawQuestion, string? fieldType = null)
    {
        if (string.IsNullOrWhiteSpace(rawQuestion)) return "";

        string normalized = rawQuestion.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (char c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(c));
        }

        string ascii = NonAlphaNumRegex.Replace(sb.ToString(), " ");
        ascii = MultiSpaceRegex.Replace(ascii, " ").Trim();

        // Limita o tamanho da chave para caber no índice UNIQUE do SQL Server (NVARCHAR(400))
        if (ascii.Length > 340)
            ascii = ascii.Substring(0, 340).TrimEnd();

        string typePrefix = string.IsNullOrWhiteSpace(fieldType) ? "text" : fieldType.Trim().ToLowerInvariant();
        return $"{typePrefix}::{ascii}";
    }

    public static bool IsReusableQuestion(string? rawQuestion, string? answer = null)
    {
        if (string.IsNullOrWhiteSpace(rawQuestion)) return false;

        string key = NormalizeQuestion(rawQuestion);
        int sepIdx = key.IndexOf("::", StringComparison.Ordinal);
        string text = sepIdx >= 0 ? key.Substring(sepIdx + 2) : key;

        if (text.Length < 6 || VolatileExactTokens.Contains(text)) return false;
        if (answer != null && answer.Length > 250) return false; // Textos longos discursivos variam por vaga

        foreach (var pat in VolatilePatterns)
        {
            if (text.Contains(pat, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    public async Task<string?> TryGetAnswerAsync(
        string question,
        string fieldType,
        IReadOnlyList<string>? availableOptions = null,
        CancellationToken ct = default)
    {
        if (!IsReusableQuestion(question)) return null;

        await EnsureCacheLoadedAsync(ct);

        string key = NormalizeQuestion(question, fieldType);
        if (!_cache.TryGetValue(key, out var entry) || string.IsNullOrWhiteSpace(entry.Answer))
            return null;

        string candidateAnswer = entry.Answer;

        // Se o campo possui opções (select/radio), só reutiliza se a resposta memorizada existir nas opções atuais!
        if (availableOptions != null && availableOptions.Count > 0)
        {
            var matched = availableOptions.FirstOrDefault(o => o.Equals(candidateAnswer, StringComparison.OrdinalIgnoreCase))
                ?? availableOptions.FirstOrDefault(o => o.Contains(candidateAnswer, StringComparison.OrdinalIgnoreCase));
            if (matched == null)
                return null;

            candidateAnswer = matched;
        }

        // Atualiza HitCount e LastUsedAt sem bloquear o fluxo em caso de erro transitório
        entry.HitCount++;
        entry.LastUsedAt = DateTime.UtcNow;
        _ = UpdateHitCountAsync(entry.Id);

        return candidateAnswer;
    }

    public async Task SaveAnswerAsync(
        string question,
        string fieldType,
        string answer,
        string source = "AI",
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(answer) || !IsReusableQuestion(question, answer))
            return;

        string key = NormalizeQuestion(question, fieldType);
        string cleanAnswer = answer.Trim();
        string cleanOriginal = question.Trim();
        if (cleanOriginal.Length > 500) cleanOriginal = cleanOriginal.Substring(0, 500);

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JobHunterDbContext>();

            var existing = await db.LearnedAnswers.FirstOrDefaultAsync(x => x.NormalizedQuestion == key, ct);
            if (existing != null)
            {
                existing.Answer = cleanAnswer;
                existing.Source = source;
                existing.HitCount++;
                existing.LastUsedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                _cache[key] = existing;
            }
            else
            {
                var entity = new LearnedAnswer
                {
                    NormalizedQuestion = key,
                    OriginalQuestion = cleanOriginal,
                    FieldType = string.IsNullOrWhiteSpace(fieldType) ? "text" : fieldType.Trim().ToLowerInvariant(),
                    Answer = cleanAnswer,
                    Source = source,
                    HitCount = 1,
                    LastUsedAt = DateTime.UtcNow,
                    CreatedAt = DateTime.UtcNow
                };
                db.LearnedAnswers.Add(entity);
                await db.SaveChangesAsync(ct);
                _cache[key] = entity;
            }
        }
        catch
        {
            // Persistência de cache nunca deve quebrar uma candidatura em andamento
        }
    }

    public async Task<List<LearnedAnswer>> GetAllAsync(CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobHunterDbContext>();
        return await db.LearnedAnswers
            .OrderByDescending(x => x.HitCount)
            .ThenByDescending(x => x.LastUsedAt)
            .ToListAsync(ct);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobHunterDbContext>();
        var entity = await db.LearnedAnswers.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return false;

        db.LearnedAnswers.Remove(entity);
        await db.SaveChangesAsync(ct);
        _cache.TryRemove(entity.NormalizedQuestion, out _);
        return true;
    }

    private async Task EnsureCacheLoadedAsync(CancellationToken ct)
    {
        if (_cacheLoaded) return;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JobHunterDbContext>();
            var all = await db.LearnedAnswers.AsNoTracking().ToListAsync(ct);
            foreach (var item in all)
            {
                _cache[item.NormalizedQuestion] = item;
            }
            _cacheLoaded = true;
        }
        catch
        {
            // Se a tabela ainda não estiver pronta, segue sem bloquear
        }
    }

    private async Task UpdateHitCountAsync(int id)
    {
        if (id <= 0) return;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<JobHunterDbContext>();
            var entity = await db.LearnedAnswers.FirstOrDefaultAsync(x => x.Id == id);
            if (entity != null)
            {
                entity.HitCount++;
                entity.LastUsedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
        }
        catch { }
    }
}
