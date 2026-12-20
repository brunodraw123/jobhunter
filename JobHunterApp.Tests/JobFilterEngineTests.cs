using JobHunterApp.Services.Filtering;
using Xunit;

namespace JobHunterApp.Tests;

public class JobFilterEngineTests
{
    private readonly JobFilterEngine _sut = new();

    #region HasDotNetOrCSharp

    [Theory]
    [InlineData("Desenvolvedor(a) Full Stack Pleno | C# .NET 8 e Angular", "")]
    [InlineData("Backend Developer", "Experiência sólida com ASP.NET Core e EF Core")]
    [InlineData("Dotnet Software Engineer", "Microservices and SQL Server")]
    [InlineData("Programador CSharp Pleno", "")]
    [InlineData("Full Stack Developer", "Conhecimento em Entity Framework e LINQ")]
    public void HasDotNetOrCSharp_ShouldReturnTrue_WhenDotNetEcosystemIsPresent(string title, string desc)
    {
        Assert.True(_sut.HasDotNetOrCSharp(title, desc));
    }

    [Theory]
    [InlineData("Fullstack Developer (PHP / JS)", "Laravel, Vue e MySQL")]
    [InlineData("Java Backend Engineer (Remote)", "Spring Boot e Kafka")]
    [InlineData("Fulstack Developer (ASP Clássico)", "VBScript e SQL")]
    [InlineData("", "")]
    public void HasDotNetOrCSharp_ShouldReturnFalse_WhenNoDotNetMention(string title, string desc)
    {
        Assert.False(_sut.HasDotNetOrCSharp(title, desc));
    }

    #endregion

    #region HasReactOrFrontend

    [Theory]
    [InlineData("React Developer", "TypeScript e Tailwind")]
    [InlineData("Desenvolvedor Front-End Pleno", "React.js e hooks")]
    [InlineData("Frontend Engineer", "Next.js e TypeScript")]
    public void HasReactOrFrontend_ShouldReturnTrue_ForWebReactAndFrontendRoles(string title, string desc)
    {
        Assert.True(_sut.HasReactOrFrontend(title, desc));
    }

    [Fact]
    public void HasReactOrFrontend_ShouldReturnFalse_ForPureReactNativeMobileRole()
    {
        Assert.False(_sut.HasReactOrFrontend("Desenvolvedor React Native Pleno", "Mobile iOS e Android"));
    }

    [Fact]
    public void HasReactOrFrontend_ShouldReturnTrue_WhenTitleHasBothReactWebAndReactNative()
    {
        Assert.True(_sut.HasReactOrFrontend("Desenvolvedor React e React Native", "Web e Mobile"));
    }

    #endregion

    #region IsSeniorOrIntern

    [Theory]
    [InlineData("Estágio em Desenvolvimento .NET")]
    [InlineData("Software Engineering Intern")]
    [InlineData("Trainee Full Stack")]
    [InlineData("Tech Lead (.NET / Angular)")]
    [InlineData("Principal Software Engineer")]
    [InlineData("Staff Engineer .NET")]
    [InlineData("Arquiteto de Software .NET")]
    [InlineData("Senior Backend Engineer (C#/.NET)")]
    [InlineData("Desenvolvedor(a) Full Stack Sênior | C# .NET 8")]
    [InlineData("Desenvolvedor Full Stack .NET Sr.")]
    public void IsSeniorOrIntern_ShouldReturnTrue_ForInternLeadershipAndPureSeniorByDefault(string title)
    {
        Assert.True(_sut.IsSeniorOrIntern(title));
    }

    [Theory]
    [InlineData("Desenvolvimento .Net Pleno/Senior AWS - Remoto")]
    [InlineData("Full Stack Developer Mid/Senior (.NET + React)")]
    [InlineData("Desenvolvedor C# Pleno - Sênior")]
    [InlineData("Desenvolvedor full stack Pleno")]
    [InlineData("Desenvolvedor full stack .NET Angular")]
    [InlineData("Full Stack Engineer")]
    public void IsSeniorOrIntern_ShouldReturnFalse_ForPlenoMidAndHybridPlenoSeniorRoles(string title)
    {
        Assert.False(_sut.IsSeniorOrIntern(title));
    }

    [Fact]
    public void IsSeniorOrIntern_ShouldAllowPureSenior_WhenAllowSeniorIsTrue()
    {
        Assert.False(_sut.IsSeniorOrIntern("Senior Full Stack .NET Developer", allowSenior: true));
        Assert.False(_sut.IsSeniorOrIntern("Desenvolvedor .NET Sênior", allowSenior: true));
    }

    [Theory]
    [InlineData("Estágio em Desenvolvimento .NET")]
    [InlineData("Tech Lead (.NET / Angular)")]
    [InlineData("Software Architect .NET")]
    public void IsSeniorOrIntern_ShouldStillRejectInternAndLeadership_EvenWhenAllowSeniorIsTrue(string title)
    {
        Assert.True(_sut.IsSeniorOrIntern(title, allowSenior: true));
    }

    #endregion

    #region IsPcdExclusive

    [Theory]
    [InlineData("[BANCO DE TALENTOS] Engenharia de Software - Exclusiva para Pessoas com Deficiência (PcD) | Remoto")]
    [InlineData("Desenvolvedor .NET Pleno - Vaga Afirmativa PcD")]
    [InlineData("Desenvolvedor Full Stack (PcD Exclusivo)")]
    public void IsPcdExclusive_ShouldReturnTrue_ForPcdExclusiveJobs(string title)
    {
        Assert.True(_sut.IsPcdExclusive(title));
    }

    [Theory]
    [InlineData("Desenvolvedor Full Stack .NET Pleno")]
    [InlineData("Software Engineer (Remote)")]
    public void IsPcdExclusive_ShouldReturnFalse_ForStandardJobs(string title)
    {
        Assert.False(_sut.IsPcdExclusive(title));
    }

    #endregion

    #region HasIncompatibleTechInTitle & IsGenericDevTitle

    [Theory]
    [InlineData("Fullstack Developer (PHP / JS)")]
    [InlineData("Java Backend Engineer (Remote)")]
    [InlineData("Python Django Developer")]
    [InlineData("Ruby on Rails Engineer")]
    [InlineData("SAP ABAP Consultant")]
    public void HasIncompatibleTechInTitle_ShouldReturnTrue_ForOtherStacks(string title)
    {
        Assert.True(_sut.HasIncompatibleTechInTitle(title));
    }

    [Theory]
    [InlineData("Desenvolvedor Full Stack .NET + React")]
    [InlineData("Software Engineer")]
    public void HasIncompatibleTechInTitle_ShouldReturnFalse_ForCompatibleOrGenericTitles(string title)
    {
        Assert.False(_sut.HasIncompatibleTechInTitle(title));
    }

    [Theory]
    [InlineData("Desenvolvedor full stack")]
    [InlineData("Full Stack Engineer")]
    [InlineData("Software Engineer, Financial Platform (Remote)")]
    [InlineData("Desenvolvedor Cloud nível PLENO")]
    public void IsGenericDevTitle_ShouldReturnTrue_ForOpenDevTitles(string title)
    {
        Assert.True(_sut.IsGenericDevTitle(title));
    }

    [Theory]
    [InlineData("Data Entry Specialist")]
    [InlineData("Especialista de Desenvolvimento")]
    [InlineData("Analista de Suporte N1")]
    public void IsGenericDevTitle_ShouldReturnFalse_ForNonDevOrUnmatchedTitles(string title)
    {
        Assert.False(_sut.IsGenericDevTitle(title));
    }

    #endregion

    #region Context Helpers & EvaluateInitialScreening (End-to-End Funnel)

    [Fact]
    public void IsReactFrontendQuery_ShouldReturnTrue_OnlyForReactQueryWithoutDotNet()
    {
        string super4 = "(\"React\" OR \"React.js\") AND (Frontend OR TypeScript) NOT (\"React Native\")";
        string super1 = "(\"Full Stack\") AND (React OR Angular) AND (\".NET\" OR \"C#\")";

        Assert.True(_sut.IsReactFrontendQuery("React", super4));
        Assert.False(_sut.IsReactFrontendQuery("React", super1));
        Assert.False(_sut.IsReactFrontendQuery("Auto", super4));
    }

    [Fact]
    public void EvaluateInitialScreening_ShouldApprovePlenoSeniorDotNetJob()
    {
        var ctx = new JobScreeningContext(IsReactFrontendSearch: false, AllowSeniorFromSavedLink: false, CandidateHasDisability: false);

        var result = _sut.EvaluateInitialScreening(
            "Desenvolvimento .Net Pleno/Senior AWS - Remoto",
            "GFT Technologies",
            "Candidatura simplificada",
            ctx);

        Assert.True(result.IsApproved);
        Assert.False(result.RequiresLiveStackInspection);
    }

    [Fact]
    public void EvaluateInitialScreening_ShouldApproveGenericTitleForLiveInspection()
    {
        var ctx = new JobScreeningContext(IsReactFrontendSearch: false, AllowSeniorFromSavedLink: false, CandidateHasDisability: false);

        var result = _sut.EvaluateInitialScreening(
            "Desenvolvedor full stack Pleno",
            "UDS Tecnologia",
            "Brasil (Remoto) · Candidatura simplificada",
            ctx);

        Assert.True(result.IsApproved);
        Assert.True(result.RequiresLiveStackInspection);
    }

    [Fact]
    public void EvaluateInitialScreening_ShouldRejectPhpRoleEvenWithFullstackTitle()
    {
        var ctx = new JobScreeningContext(IsReactFrontendSearch: false, AllowSeniorFromSavedLink: false, CandidateHasDisability: false);

        var result = _sut.EvaluateInitialScreening(
            "Fullstack Developer (PHP / JS)",
            "Vortigo Digital",
            "Candidatura simplificada",
            ctx);

        Assert.False(result.IsApproved);
        Assert.Contains("Stack Incompatível", result.AuditReason);
    }

    [Fact]
    public void EvaluateInitialScreening_ShouldRejectPcdExclusive_WhenCandidateHasNoDisability()
    {
        var ctx = new JobScreeningContext(IsReactFrontendSearch: false, AllowSeniorFromSavedLink: false, CandidateHasDisability: false);

        var result = _sut.EvaluateInitialScreening(
            "Engenharia de Software - Exclusiva para Pessoas com Deficiência (PcD)",
            "Empresa X",
            ".NET C#",
            ctx);

        Assert.False(result.IsApproved);
        Assert.Contains("PcD", result.AuditReason);
    }

    [Fact]
    public void EvaluateInitialScreening_ShouldAllowReactOnlyJob_WhenSuperFilter4IsActive()
    {
        var ctx = new JobScreeningContext(IsReactFrontendSearch: true, AllowSeniorFromSavedLink: false, CandidateHasDisability: false);

        var result = _sut.EvaluateInitialScreening(
            "Front-End React TypeScript Pleno",
            "Tech Startup",
            "React, TypeScript, Tailwind",
            ctx);

        Assert.True(result.IsApproved);
        Assert.True(_sut.MatchesLiveRequiredStack(
            "Front-End React TypeScript Pleno",
            "Procuramos dev React e TypeScript para nosso time web.",
            allowReactOnly: true));
    }

    [Fact]
    public void EvaluateInitialScreening_ShouldAllowSeniorRole_WhenComingFromSeniorSavedLink()
    {
        bool allowSenior = _sut.AllowsSeniorFromSavedUrl("https://www.linkedin.com/jobs/search-results/?keywords=senior%20full%20stack%20.net");
        var ctx = new JobScreeningContext(IsReactFrontendSearch: false, AllowSeniorFromSavedLink: allowSenior, CandidateHasDisability: false);

        var result = _sut.EvaluateInitialScreening(
            "Senior Full Stack .NET Developer",
            "Global Tech",
            "C# .NET 8 React",
            ctx);

        Assert.True(allowSenior);
        Assert.True(result.IsApproved);
    }

    #endregion
}
