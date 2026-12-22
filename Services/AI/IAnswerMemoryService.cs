using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using JobHunterApp.Models;

namespace JobHunterApp.Services.AI;

/// <summary>
/// Serviço de Memória de Respostas (Answer Memory).
/// Armazena e recupera respostas validadas de perguntas de formulário para reutilização instantânea (0 ms, custo zero).
/// </summary>
public interface IAnswerMemoryService
{
    Task<string?> TryGetAnswerAsync(
        string question,
        string fieldType,
        IReadOnlyList<string>? availableOptions = null,
        CancellationToken ct = default);

    Task SaveAnswerAsync(
        string question,
        string fieldType,
        string answer,
        string source = "AI",
        CancellationToken ct = default);

    Task<List<LearnedAnswer>> GetAllAsync(CancellationToken ct = default);

    Task<bool> DeleteAsync(int id, CancellationToken ct = default);
}
