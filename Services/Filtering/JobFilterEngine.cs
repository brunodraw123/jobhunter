using System;
using System.Text.RegularExpressions;

namespace JobHunterApp.Services.Filtering;

/// <summary>
/// Motor determinístico de regras de triagem de vagas (SRP).
/// Centraliza validações puras de stack, senioridade, elegibilidade PcD e títulos genéricos.
/// </summary>
public class JobFilterEngine : IJobFilterEngine
{
    private static readonly Regex DotNetRegex = new(
        @"(\.net|dotnet|c#|csharp|c\s*sharp|asp\.net|aspnet|\bnet\s*(core|framework|\d+)\b|\bef\s*core\b|\bentity\s*framework\b|\blinq\b)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ReactNativeRegex = new(
        @"\breact\s*native\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ReactWebRegex = new(
        @"\breact(\.js|js)?\b(?!\s*native)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ReactOrFrontendRegex = new(
        @"(\breact(\.js|js)?\b|\bfront[\s-]*end\b|\btypescript\b|\bnext\.?js\b)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PcdExclusiveRegex = new(
        @"(exclusiv[ao].*(pcd|defici[êe]ncia)|vaga\s+afirmativa.*(pcd|defici[êe]ncia)|\bpcd\b.*exclusiv|\bpara\s+pessoas\s+com\s+defici[êe]ncia)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex InternRegex = new(
        @"\b(estágio|estagio|estagiário|estagiario|intern|internship|trainee|aprendiz)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex LeadershipRegex = new(
        @"\b(tech\s*lead|principal|staff|architect|arquiteto|director|diretor|gerente|head\s*of)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SeniorRegex = new(
        @"\b(senior|sênior|sr\b|sr\.|lead)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PlenoMidRegex = new(
        @"\b(pleno|pl\b|pl\.|mid|mid-level|midlevel)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex IncompatibleTechRegex = new(
        @"\b(python|django|flask|fastapi|java\b|spring|springboot|php\b|laravel|symfony|ruby|rails|golang|go\b|rust\b|flutter|swift|kotlin|android|ios|salesforce|sap\b|abap)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex GenericDevTitleRegex = new(
        @"\b(fullstack|full\s*stack|backend|back\s*end|software\s*engineer|desenvolvedor|programador|developer|engenheiro\s*de\s*software|web\s*developer)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public bool HasDotNetOrCSharp(string title, string desc)
    {
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(desc))
            return false;

        string fullContext = $"{title} {desc}".ToLowerInvariant();
        if (DotNetRegex.IsMatch(fullContext))
            return true;

        return fullContext.Contains(".net")
            || fullContext.Contains("dotnet")
            || fullContext.Contains("c#")
            || fullContext.Contains("csharp")
            || fullContext.Contains("c sharp")
            || fullContext.Contains("asp.net")
            || fullContext.Contains("aspnet")
            || fullContext.Contains("net core")
            || fullContext.Contains("net framework")
            || fullContext.Contains("net 6")
            || fullContext.Contains("net 7")
            || fullContext.Contains("net 8")
            || fullContext.Contains("net 9")
            || fullContext.Contains("entity framework")
            || fullContext.Contains("ef core");
    }

    public bool HasReactOrFrontend(string title, string desc)
    {
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(desc))
            return false;

        string safeTitle = title ?? string.Empty;
        if (ReactNativeRegex.IsMatch(safeTitle) && !ReactWebRegex.IsMatch(safeTitle))
            return false;

        string fullContext = $"{title} {desc}".ToLowerInvariant();
        return ReactOrFrontendRegex.IsMatch(fullContext);
    }

    public bool IsPcdExclusive(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return false;

        return PcdExclusiveRegex.IsMatch(title);
    }

    public bool IsSeniorOrIntern(string title, bool allowSenior = false)
    {
        if (string.IsNullOrWhiteSpace(title))
            return false;

        if (InternRegex.IsMatch(title))
            return true;

        if (LeadershipRegex.IsMatch(title))
            return true;

        if (SeniorRegex.IsMatch(title))
        {
            if (PlenoMidRegex.IsMatch(title))
                return false;

            return !allowSenior;
        }

        return false;
    }

    public bool HasIncompatibleTechInTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return false;

        return IncompatibleTechRegex.IsMatch(title);
    }

    public bool IsGenericDevTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return false;

        return GenericDevTitleRegex.IsMatch(title);
    }

    public bool IsReactFrontendQuery(string? targetStack, string? customQuery)
    {
        return string.Equals(targetStack, "React", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(customQuery)
            && !HasDotNetOrCSharp(customQuery, string.Empty);
    }

    public bool AllowsSeniorFromSavedUrl(string? customSearchUrl)
    {
        return !string.IsNullOrWhiteSpace(customSearchUrl)
            && customSearchUrl.Contains("senior", StringComparison.OrdinalIgnoreCase);
    }

    public bool MatchesLiveRequiredStack(string title, string liveDescription, bool allowReactOnly)
    {
        return HasDotNetOrCSharp(title, liveDescription)
            || (allowReactOnly && HasReactOrFrontend(title, liveDescription));
    }

    public JobScreeningResult EvaluateInitialScreening(string title, string company, string desc, JobScreeningContext context)
    {
        if (!context.CandidateHasDisability && IsPcdExclusive(title))
        {
            return new JobScreeningResult(
                IsApproved: false,
                LogMessage: $"🚫 [FILTRO ELEGIBILIDADE] Descartando: '{title}' ({company}) -> Vaga exclusiva PcD.",
                AuditReason: $"Elegibilidade: Vaga exclusiva para PcD ('{title}')");
        }

        if (IsSeniorOrIntern(title, context.AllowSeniorFromSavedLink))
        {
            return new JobScreeningResult(
                IsApproved: false,
                LogMessage: $"🚫 [FILTRO SENIORIDADE] Descartando: '{title}' ({company}) -> Nível Sênior/Lead/Estágio ignorado. Foco: Pleno/Júnior.",
                AuditReason: $"Senioridade Incompatível: Título classificado como Sênior ou Estágio ('{title}')");
        }

        bool hasAllowedStackInTitle = HasDotNetOrCSharp(title, string.Empty)
            || (context.IsReactFrontendSearch && HasReactOrFrontend(title, string.Empty));

        if (HasIncompatibleTechInTitle(title) && !hasAllowedStackInTitle)
        {
            return new JobScreeningResult(
                IsApproved: false,
                LogMessage: $"🚫 [FILTRO STACK] Descartando: '{title}' ({company}) -> Título com stack incompatível (Java/Python/PHP/etc).",
                AuditReason: $"Stack Incompatível no Título: '{title}'");
        }

        bool hasDotNetExplicit = HasDotNetOrCSharp(title, desc);
        bool hasReactExplicit = context.IsReactFrontendSearch && HasReactOrFrontend(title, desc);
        bool isGenericDev = IsGenericDevTitle(title);

        if (!hasDotNetExplicit && !hasReactExplicit && !isGenericDev)
        {
            string expectedStackMsg = context.IsReactFrontendSearch ? "React / Front-End ou .NET / C#" : ".NET / C#";
            return new JobScreeningResult(
                IsApproved: false,
                LogMessage: $"🛡️ [FILTRO OBRIGATÓRIO STACK] Descartando: '{title}' ({company}) -> Sem menção a {expectedStackMsg} no cartão inicial.",
                AuditReason: $"Filtro Obrigatório: Vaga sem menção a {expectedStackMsg}");
        }

        if (!hasDotNetExplicit && !hasReactExplicit && isGenericDev)
        {
            return new JobScreeningResult(
                IsApproved: true,
                LogMessage: $"🔍 [TRIAGEM GENÉRICA] '{title}' ({company}) -> Título fullstack/aberto; descrição completa será inspecionada ao vivo no LinkedIn.",
                RequiresLiveStackInspection: true);
        }

        return new JobScreeningResult(IsApproved: true);
    }
}
