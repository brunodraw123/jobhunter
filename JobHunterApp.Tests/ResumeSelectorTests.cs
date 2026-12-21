using System;
using System.IO;
using JobHunterApp.Services.Resume;
using Xunit;

namespace JobHunterApp.Tests;

public class ResumeSelectorTests
{
    private readonly ResumeSelector _sut = new(new ResumeFileOptions(
        Backend: "CV_NET_Backend.docx",
        FullstackReact: "CV_Fullstack_NET_React.docx",
        FullstackAngular: "CV_Fullstack_NET_Angular.docx"));

    #region Stack Detection

    [Fact]
    public void AnalyzeJob_ShouldSelectBackend_WhenTitleIsExplicitlyBackend()
    {
        var result = _sut.AnalyzeJob(
            "Desenvolvedor Backend .NET Pleno",
            "Experiência com C#, ASP.NET Core, SQL Server e integração com front-end em React.",
            "Empresa Tech",
            "Brasil (Remoto)");

        Assert.Equal("DotNet_Backend", result.Stack);
        Assert.Equal("PT", result.Language);
        Assert.Equal("CV_NET_Backend.docx", result.CvFileName);
    }

    [Fact]
    public void AnalyzeJob_ShouldSelectAngular_WhenFullstackMentionsAngular()
    {
        var result = _sut.AnalyzeJob(
            "Desenvolvedor(a) Full Stack Pleno | C# .NET 8 e Angular",
            "Requisitos: atuação com C#, .NET 8, Angular, RxJS e SQL Server. Benefícios: vale refeição e plano de saúde.",
            "SIS Innov & Tech",
            "Brasil (Remoto)");

        Assert.Equal("DotNet_Angular", result.Stack);
        Assert.Equal("PT", result.Language);
        Assert.Equal("CV_Fullstack_NET_Angular.docx", result.CvFileName);
    }

    [Fact]
    public void AnalyzeJob_ShouldSelectReact_WhenFullstackMentionsReactOrGenericFrontend()
    {
        var result = _sut.AnalyzeJob(
            "Desenvolvedor Full Stack Pleno",
            "Estamos buscando desenvolvedor com experiência em C#, .NET Core, React e TypeScript. Contratação CLT.",
            "UDS Tecnologia",
            "Brasil (Remoto)");

        Assert.Equal("DotNet_React", result.Stack);
        Assert.Equal("PT", result.Language);
        Assert.Equal("CV_Fullstack_NET_React.docx", result.CvFileName);
    }

    #endregion

    #region Language Detection & UI Noise Cleaning

    [Fact]
    public void AnalyzeJob_ShouldDetectEnglish_EvenWithPortugueseLinkedInUiNoise()
    {
        string noisyDescription = @"
            Candidatura simplificada · Mais de 100 candidaturas · Há 2 dias · Avaliando candidaturas · Para negócios · Minha rede
            About the role: We are looking for a Full-Stack Developer with strong hands-on experience building enterprise web applications with C#, .NET 8, React, and SQL Server.
            Key responsibilities: Design REST APIs, collaborate with our engineering team, and deliver clean code.
            Requirements: 3+ years of experience, fluent English, Remote (LATAM).
        ";

        var result = _sut.AnalyzeJob(
            "Full-Stack Developer",
            noisyDescription,
            "Milestone One",
            "Brasil (Remoto)");

        Assert.Equal("EN", result.Language);
        Assert.Equal("DotNet_React", result.Stack);
        Assert.Equal("CV_Fullstack_NET_React_EN.docx", result.CvFileName);
        Assert.True(result.EnScore > result.PtScore);
    }

    [Fact]
    public void AnalyzeJob_ShouldDetectEnglish_ForInternationalLatamContractorRole()
    {
        var result = _sut.AnalyzeJob(
            ".NET Backend Developer",
            "Remote (LATAM), USD contractor role working with C#, ASP.NET Core, Azure and microservices.",
            "BairesDev",
            "Latin America (Remote)");

        Assert.Equal("EN", result.Language);
        Assert.Equal("DotNet_Backend", result.Stack);
        Assert.Equal("CV_NET_Backend_EN.docx", result.CvFileName);
    }

    [Fact]
    public void AnalyzeJob_ShouldIgnoreRecommendedSimilarJobsSection_WhenCuttingOffNoise()
    {
        string ptJobWithEnRecommendations = @"
            Sobre a vaga: Estamos buscando pessoa desenvolvedora .NET com experiência em C#, APIs REST, SQL Server e Angular.
            Requisitos: experiência em desenvolvimento web, conhecimento em bancos relacionais, atuação remota, benefícios CLT.
            Vagas semelhantes
            We are looking for a Senior Software Engineer in the United States with fluent English and USD salary requirements responsibilities qualifications.
        ";

        var result = _sut.AnalyzeJob(
            "Desenvolvedor Full Stack .NET Angular",
            ptJobWithEnRecommendations,
            "Empresa Nacional",
            "Brasil (Remoto)");

        Assert.Equal("PT", result.Language);
        Assert.Equal("DotNet_Angular", result.Stack);
        Assert.Equal("CV_Fullstack_NET_Angular.docx", result.CvFileName);
    }

    #endregion

    #region Custom Options & File Resolution Fallback

    [Fact]
    public void AnalyzeJob_ShouldUseConfiguredCustomFileNames()
    {
        var custom = new ResumeSelector(new ResumeFileOptions(
            Backend: "Custom_Backend.docx",
            FullstackReact: "Custom_React.docx",
            FullstackAngular: "Custom_Angular.docx"));

        var result = custom.AnalyzeJob(
            "Backend C# .NET Engineer",
            "We are seeking a Backend Developer with C#, .NET and SQL Server. Requirements: 4 years of experience.",
            "Global Corp",
            "Remote (LATAM)");

        Assert.Equal("EN", result.Language);
        Assert.Equal("Custom_Backend_EN.docx", result.CvFileName);
    }

    [Fact]
    public void ResolveExistingResumePath_ShouldReturnPreferredFile_WhenItExists()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "jobhunter_cv_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string enFile = Path.Combine(tempDir, "CV_NET_Backend_EN.docx");
            File.WriteAllText(enFile, "dummy");

            var resolved = _sut.ResolveExistingResumePath(tempDir, "CV_NET_Backend_EN.docx");

            Assert.False(resolved.UsedFallback);
            Assert.Equal("CV_NET_Backend_EN.docx", resolved.FileName);
            Assert.Equal(enFile, resolved.FullPath);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ResolveExistingResumePath_ShouldFallbackToBaseDocx_WhenEnglishVersionIsMissing()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "jobhunter_cv_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string ptFile = Path.Combine(tempDir, "CV_NET_Backend.docx");
            File.WriteAllText(ptFile, "dummy");

            var resolved = _sut.ResolveExistingResumePath(tempDir, "CV_NET_Backend_EN.docx");

            Assert.True(resolved.UsedFallback);
            Assert.Equal("CV_NET_Backend.docx", resolved.FileName);
            Assert.Equal(ptFile, resolved.FullPath);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    #endregion
}
