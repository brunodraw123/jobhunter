namespace JobHunterApp.Services.Resume;

public record ResumeFileOptions(
    string Backend = "CV_NET_Backend.docx",
    string FullstackReact = "CV_Fullstack_NET_React.docx",
    string FullstackAngular = "CV_Fullstack_NET_Angular.docx"
);

public record JobAnalysisResult(
    string Language,       // "EN" or "PT"
    string Stack,          // "DotNet_Backend", "DotNet_React", "DotNet_Angular"
    string CvFileName,     // e.g. "CV_Fullstack_NET_React_EN.docx"
    int EnScore,
    int PtScore
);

public record ResolvedResumeFile(
    string FileName,
    string FullPath,
    bool UsedFallback
);

public interface IResumeSelector
{
    JobAnalysisResult AnalyzeJob(string title, string desc, string company = "", string location = "");
    ResolvedResumeFile ResolveExistingResumePath(string cvDirectory, string preferredFileName);
}
