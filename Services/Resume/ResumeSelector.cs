using System;
using System.IO;
using Microsoft.Extensions.Configuration;

namespace JobHunterApp.Services.Resume;

/// <summary>
/// Analisa título, descrição, empresa e localização de uma vaga para determinar
/// idioma (PT/EN), stack principal e arquivo de currículo ideal (SRP).
/// </summary>
public class ResumeSelector : IResumeSelector
{
    private readonly ResumeFileOptions _fileOptions;

    private static readonly string[] LinkedInUiPhrases =
    {
        "candidatura simplificada", "mais de 100 candidaturas", "menos de 10 candidaturas",
        "para negócios", "minha rede", "conheça a equipe de contratação", "pessoas que você pode contatar",
        "anunciante da vaga", "enviar mensagem", "sobre a empresa", "avançar", "voltar", "revisar",
        "exibir mais", "nas últimas 24 horas", "avaliação de competências", "política de privacidade",
        "ver currículo", "status da candidatura", "candidatura enviada", "há 1 dia", "há 2 dias",
        "há 3 dias", "há 4 dias", "há 5 dias", "há 6 dias", "há 1 semana", "há 2 semanas", "há horas",
        "promovida por quem está contratando", "ainda não há estatísticas", "avaliando candidaturas"
    };

    private static readonly string[] RecommendedCutoffs =
    {
        "vagas semelhantes", "similar jobs", "pessoas também viram", "people also viewed",
        "explore mais vagas", "explore similar jobs", "mais vagas de", "more jobs from"
    };

    private static readonly string[] AngularKeys = { "angular", "angularjs", "ng-", "rxjs" };
    private static readonly string[] ReactKeys = { "react", "reactjs", "react.js", "next.js", "nextjs", "redux" };
    private static readonly string[] FrontendGenericKeys =
    {
        "frontend", "front-end", "front end", "fullstack", "full stack", "full-stack",
        "javascript", "typescript", "html5", "css", "material-ui", "material ui", "mui",
        "ui developer", "web developer", "front developer"
    };
    private static readonly string[] BackendKeys =
    {
        "backend", "back-end", "back end", "c#", ".net", "dotnet", "csharp", "asp.net",
        "entity framework", "sql server", "sqlserver", "api", "rest api", "microserviços", "microservices"
    };

    private static readonly string[] EnStopWords =
    {
        " the ", " and ", " with ", " for ", " you ", " our ", " that ", " this ", " from ",
        " have ", " will ", " your ", " are ", " we ", " is ", " in ", " to ", " of ", " on ", " as ", " about "
    };

    private static readonly string[] PtStopWords =
    {
        " de ", " da ", " do ", " das ", " dos ", " em ", " para ", " com ", " que ", " não ",
        " uma ", " um ", " como ", " seus ", " sua ", " você ", " nosso ", " nossa ", " na ", " no "
    };

    private static readonly string[] DefinitiveEnPhrases =
    {
        "we are seeking", "we are looking for", "the ideal candidate", "candidate will have",
        "candidate must have", "hands-on experience", "experience building", "experience maintaining",
        "enterprise web applications", "bachelor's degree", "degree in computer science",
        "remote (brazil)", "remote (latam)", "hybrid (brazil)", "proven experience",
        "key responsibilities", "what you'll do", "what you will do", "about the role",
        "about the job", "who you are", "must have", "nice to have", "responsibilities:",
        "requirements:", "qualifications:", "years of experience", "working knowledge of",
        "proficiency in", "strong understanding of", "ability to work", "fluent english",
        "solid understanding", "track record", "fast-paced", "role overview", "job summary"
    };

    private static readonly string[] EnKeywords =
    {
        "requirements", "responsibilities", "qualifications", "experience with",
        "we are looking for", "about the role", "about the job", "must have", "must-have",
        "nice to have", "nice-to-have", "software engineer", "developer", "remote",
        "english", "benefits", "years of experience", "about you", "what you will do",
        "key responsibilities", "perks", "full-time", "bachelor", "degree", "salary",
        "team", "working with", "join our", "growth", "skills", "competencies", "plus",
        "apply", "company", "culture", "minimum qualifications", "preferred qualifications",
        "position", "contract", "hourly", "rate", "usd", "fhir", "gcp", "azure", "latin america",
        "latin american", "latin-america"
    };

    private static readonly string[] PtKeywords =
    {
        "requisitos", "responsabilidades", "qualificações", "qualificacoes",
        "experiência em", "experiência com", "experiencia em", "experiencia com",
        "estamos buscando", "sobre a vaga", "habilidades", "diferencial", "diferenciais",
        "desenvolvedor", "desenvolvedora", "benefícios", "beneficios", "atuação", "atuacao",
        "contratação", "contratacao", "vale refeição", "vale transporte", "plano de saúde",
        "nosso time", "faça parte", "conhecimento em", "atividades", "formação", "superior completo",
        "regime clt", "regime pj"
    };

    private static readonly string[] InternationalIndicators =
    {
        "hyqoo", "georgiatek", "turing", "bairesdev", "crossover", "epam", "globant",
        "encora", "avenue code", "wizeline", "cognizant", "infosys", "américa latina",
        "america latina", "latin america", "latam", "remote (brazil)", "remote (latam)",
        "fluent english", "advanced english", "bilingual", "usd", "contractor", "b2b"
    };

    public ResumeSelector(IConfiguration? config = null)
        : this(LoadOptionsFromConfig(config))
    {
    }

    public ResumeSelector(ResumeFileOptions fileOptions)
    {
        _fileOptions = fileOptions ?? new ResumeFileOptions();
    }

    private static ResumeFileOptions LoadOptionsFromConfig(IConfiguration? config)
    {
        if (config == null) return new ResumeFileOptions();
        return new ResumeFileOptions(
            Backend: string.IsNullOrWhiteSpace(config["JobHunter:Resumes:Backend"])
                ? "CV_NET_Backend.docx"
                : config["JobHunter:Resumes:Backend"]!,
            FullstackReact: string.IsNullOrWhiteSpace(config["JobHunter:Resumes:FullstackReact"])
                ? "CV_Fullstack_NET_React.docx"
                : config["JobHunter:Resumes:FullstackReact"]!,
            FullstackAngular: string.IsNullOrWhiteSpace(config["JobHunter:Resumes:FullstackAngular"])
                ? "CV_Fullstack_NET_Angular.docx"
                : config["JobHunter:Resumes:FullstackAngular"]!
        );
    }

    public JobAnalysisResult AnalyzeJob(string title, string desc, string company = "", string location = "")
    {
        string safeTitle = title ?? string.Empty;
        string cleanText = CleanLinkedInUiNoise($"{safeTitle} {company} {location} {desc}");

        var (stack, baseCv) = DetectStackAndBaseCv(safeTitle, cleanText);
        var (isEnglish, enTotalScore, ptTotalScore) = DetectLanguage(cleanText);

        string language = isEnglish ? "EN" : "PT";
        string cvFileName = isEnglish ? BuildEnglishFileName(baseCv) : baseCv;

        return new JobAnalysisResult(language, stack, cvFileName, enTotalScore, ptTotalScore);
    }

    public ResolvedResumeFile ResolveExistingResumePath(string cvDirectory, string preferredFileName)
    {
        string fullPath = Path.Combine(cvDirectory, preferredFileName);
        if (File.Exists(fullPath))
        {
            return new ResolvedResumeFile(preferredFileName, fullPath, UsedFallback: false);
        }

        string fallbackFileName = preferredFileName.Replace("_EN.docx", ".docx", StringComparison.OrdinalIgnoreCase);
        string fallbackPath = Path.Combine(cvDirectory, fallbackFileName);
        if (!fallbackFileName.Equals(preferredFileName, StringComparison.OrdinalIgnoreCase) && File.Exists(fallbackPath))
        {
            return new ResolvedResumeFile(fallbackFileName, fallbackPath, UsedFallback: true);
        }

        return new ResolvedResumeFile(preferredFileName, fullPath, UsedFallback: false);
    }

    private static string CleanLinkedInUiNoise(string rawText)
    {
        string cleanText = (rawText ?? string.Empty).ToLowerInvariant();
        foreach (var phrase in LinkedInUiPhrases)
        {
            cleanText = cleanText.Replace(phrase, " ");
        }

        foreach (var cutoff in RecommendedCutoffs)
        {
            int cutoffIdx = cleanText.IndexOf(cutoff, StringComparison.OrdinalIgnoreCase);
            if (cutoffIdx != -1 && cutoffIdx > 80)
            {
                cleanText = cleanText.Substring(0, cutoffIdx);
            }
        }

        return cleanText;
    }

    private (string Stack, string BaseCv) DetectStackAndBaseCv(string title, string cleanText)
    {
        string titleNorm = title.ToLowerInvariant();
        bool titleIsBackend = titleNorm.Contains("backend") || titleNorm.Contains("back-end") || titleNorm.Contains("back end");
        bool titleIsReact = titleNorm.Contains("react") || titleNorm.Contains("next.js") || titleNorm.Contains("nextjs");
        bool titleIsAngular = titleNorm.Contains("angular");
        bool titleIsFullstack = titleNorm.Contains("fullstack") || titleNorm.Contains("full stack") || titleNorm.Contains("full-stack");

        int angularWeight = 0;
        int reactWeight = 0;
        int frontendGenericWeight = 0;
        int backendWeight = 0;

        foreach (var k in AngularKeys) { if (cleanText.Contains(k)) angularWeight += 4; }
        foreach (var k in ReactKeys) { if (cleanText.Contains(k)) reactWeight += 4; }
        foreach (var k in FrontendGenericKeys) { if (cleanText.Contains(k)) frontendGenericWeight += 1; }
        foreach (var k in BackendKeys) { if (cleanText.Contains(k)) backendWeight += 3; }

        if (titleIsBackend) backendWeight += 10;
        if (titleIsAngular) angularWeight += 10;
        if (titleIsReact) reactWeight += 10;
        if (titleIsFullstack) { reactWeight += 3; frontendGenericWeight += 3; }

        if (titleIsBackend && !titleIsReact && !titleIsAngular)
            return ("DotNet_Backend", _fileOptions.Backend);

        if (angularWeight > reactWeight && angularWeight > 0 && (angularWeight > backendWeight || titleIsAngular))
            return ("DotNet_Angular", _fileOptions.FullstackAngular);

        if (titleIsFullstack)
        {
            return (angularWeight > reactWeight && angularWeight > 0)
                ? ("DotNet_Angular", _fileOptions.FullstackAngular)
                : ("DotNet_React", _fileOptions.FullstackReact);
        }

        if (reactWeight > 0 && reactWeight > angularWeight && (reactWeight >= backendWeight || titleIsReact))
            return ("DotNet_React", _fileOptions.FullstackReact);

        if (backendWeight >= (reactWeight + frontendGenericWeight))
            return ("DotNet_Backend", _fileOptions.Backend);

        if (reactWeight > 0 || frontendGenericWeight > backendWeight)
            return ("DotNet_React", _fileOptions.FullstackReact);

        return ("DotNet_Backend", _fileOptions.Backend);
    }

    private static (bool IsEnglish, int EnScore, int PtScore) DetectLanguage(string cleanText)
    {
        int enWordCount = 0;
        foreach (var sw in EnStopWords)
            enWordCount += CountWordOccurrences(cleanText, sw);

        int ptWordCount = 0;
        foreach (var sw in PtStopWords)
            ptWordCount += CountWordOccurrences(cleanText, sw);

        int definitiveEnMatches = 0;
        foreach (var phrase in DefinitiveEnPhrases)
        {
            if (cleanText.Contains(phrase)) definitiveEnMatches++;
        }

        int enKeywordScore = definitiveEnMatches * 8;
        foreach (var kw in EnKeywords)
        {
            if (cleanText.Contains(kw)) enKeywordScore += 3;
        }

        int ptKeywordScore = 0;
        foreach (var kw in PtKeywords)
        {
            if (cleanText.Contains(kw)) ptKeywordScore += 3;
        }

        bool isInternationalContext = false;
        foreach (var indicator in InternationalIndicators)
        {
            if (cleanText.Contains(indicator))
            {
                isInternationalContext = true;
                break;
            }
        }

        int enTotalScore = (enWordCount * 2) + enKeywordScore + (isInternationalContext ? 20 : 0);
        int ptTotalScore = (ptWordCount * 2) + ptKeywordScore;

        bool isEnglish = enTotalScore > ptTotalScore
            || definitiveEnMatches >= 2
            || (definitiveEnMatches >= 1 && enWordCount >= 2)
            || (isInternationalContext && ptKeywordScore <= 8);

        return (isEnglish, enTotalScore, ptTotalScore);
    }

    private static string BuildEnglishFileName(string baseCv)
    {
        if (baseCv.EndsWith("_EN.docx", StringComparison.OrdinalIgnoreCase))
            return baseCv;
        return baseCv.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)
            ? baseCv.Substring(0, baseCv.Length - 5) + "_EN.docx"
            : baseCv + "_EN";
    }

    private static int CountWordOccurrences(string source, string sub)
    {
        if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(sub)) return 0;
        int count = 0, n = 0;
        while ((n = source.IndexOf(sub, n, StringComparison.OrdinalIgnoreCase)) != -1)
        {
            n += sub.Length;
            count++;
        }
        return count;
    }
}
