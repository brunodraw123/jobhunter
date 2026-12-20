namespace JobHunterApp.Services.Filtering;

public record JobScreeningContext(
    bool IsReactFrontendSearch,
    bool AllowSeniorFromSavedLink,
    bool CandidateHasDisability
);

public record JobScreeningResult(
    bool IsApproved,
    string? LogMessage = null,
    string? AuditReason = null,
    bool RequiresLiveStackInspection = false
);

public interface IJobFilterEngine
{
    bool HasDotNetOrCSharp(string title, string desc);
    bool HasReactOrFrontend(string title, string desc);
    bool IsPcdExclusive(string title);
    bool IsSeniorOrIntern(string title, bool allowSenior = false);
    bool HasIncompatibleTechInTitle(string title);
    bool IsGenericDevTitle(string title);
    bool IsReactFrontendQuery(string? targetStack, string? customQuery);
    bool AllowsSeniorFromSavedUrl(string? customSearchUrl);
    bool MatchesLiveRequiredStack(string title, string liveDescription, bool allowReactOnly);
    JobScreeningResult EvaluateInitialScreening(string title, string company, string desc, JobScreeningContext context);
}
