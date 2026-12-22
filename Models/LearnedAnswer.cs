using System;

namespace JobHunterApp.Models;

/// <summary>
/// Memória persistente de respostas de formulários (Answer Memory).
/// Armazena perguntas normalizadas respondidas com sucesso pela IA ou pelo usuário,
/// permitindo reutilização instantânea (0 ms, custo zero) em futuras candidaturas.
/// </summary>
public class LearnedAnswer
{
    public int Id { get; set; }
    public string NormalizedQuestion { get; set; } = "";
    public string OriginalQuestion { get; set; } = "";
    public string FieldType { get; set; } = "text"; // "text", "select", "radio", "checkbox"
    public string Answer { get; set; } = "";
    public string Source { get; set; } = "AI"; // "AI", "Manual"
    public int HitCount { get; set; } = 1;
    public DateTime LastUsedAt { get; set; } = DateTime.UtcNow;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
