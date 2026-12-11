using System.Text.Json.Serialization;

namespace JobHunterApp.Models;

public class CandidateProfile
{
    [JsonPropertyName("DadosPessoais")]
    public PersonalData DadosPessoais { get; set; } = new();

    [JsonPropertyName("Expectativas")]
    public Expectations Expectativas { get; set; } = new();

    [JsonPropertyName("TempoExperienciaAnos")]
    public ExperienceYears TempoExperienciaAnos { get; set; } = new();

    [JsonPropertyName("RespostasPadrao")]
    public DefaultAnswers RespostasPadrao { get; set; } = new();

    [JsonPropertyName("SobreMim")]
    public string SobreMim { get; set; } = "Desenvolvedor de Software com sólida experiência em desenvolvimento Back-End e Front-End, atuando principalmente com .NET, C#, APIs REST e integrações entre sistemas. No Front-End, possuo experiência com React, Angular e AngularJS, desenvolvendo interfaces responsivas e alinhadas às necessidades do negócio. Atuei na manutenção de aplicações legadas em VB6 e Windows Forms, além da criação de relatórios corporativos com Report Builder, automatização de processos internos e suporte técnico. Também participei de iniciativas de modernização de aplicações e adaptação de soluções para o ambiente web. Tenho experiência com SQL Server e MySQL, realizando consultas, integrações e manipulação de dados para suporte às aplicações corporativas. Ao longo da minha trajetória, também participei de projetos em modelo freelance e tive vivência com soluções voltadas ao segmento logístico, especialmente TMS e, em menor escala, WMS. Além das atividades técnicas, participei do levantamento de requisitos e definição de escopos em alguns projetos, contribuindo com estimativas de esforço e alinhamento das necessidades do negócio junto às equipes e clientes. Possuo familiaridade com conceitos de microsserviços, boas práticas de desenvolvimento, programação orientada a objetos e versionamento de código com Git. Sigo aprimorando continuamente meus conhecimentos em arquitetura de software, Linux e afins.";

    [JsonPropertyName("SobreMimEN")]
    public string SobreMimEN { get; set; } = "Software Developer with strong experience in Back-End and Front-End development, primarily working with .NET, C#, REST APIs, and system integrations. On the Front-End, experienced with React, Angular, and AngularJS, building responsive and business-driven interfaces. Experienced in maintaining legacy systems in VB6 and Windows Forms, creating enterprise reports with Report Builder, and process automation. Solid background in SQL Server and MySQL. Industry experience in transportation & logistics (TMS and WMS). Familiar with microservices architecture, OOP, Git, and Linux.";

    [JsonPropertyName("ResumoCurto")]
    public string ResumoCurto { get; set; } = "Desenvolvedor Full Stack com sólida vivência em .NET, C#, APIs REST, React e Angular. Experiência comprovada em sistemas corporativos e logística (TMS/WMS), migração de legados para web, SQL Server e MySQL.";

    [JsonPropertyName("HistoricoProfissional")]
    public WorkHistory HistoricoProfissional { get; set; } = new();

    [JsonPropertyName("Educacao")]
    public EducationDetails Educacao { get; set; } = new();
}

public class PersonalData
{
    public string NomeCompleto { get; set; } = "";
    public string Email { get; set; } = "";
    public string SenhaLinkedIn { get; set; } = "";
    public string Telefone { get; set; } = "";
    public string Cidade { get; set; } = "";
    public string Estado { get; set; } = "";
    public string Pais { get; set; } = "Brasil";
    public string LinkedIn { get; set; } = "";
}

public class Expectations
{
    public string PretensaoSalarialCLT { get; set; } = "";
    public string PretensaoSalarialPJ { get; set; } = "";
    public string DisponibilidadeInicio { get; set; } = "Imediata";
    public string ModeloTrabalho { get; set; } = "100% Remoto";
}

public class ExperienceYears
{
    public int CSharp { get; set; } = 4;
    public int DotNet { get; set; } = 4;
    public int SQLServer { get; set; } = 4;
    public int MySQL { get; set; } = 3;
    public int React { get; set; } = 2;
    public int Angular { get; set; } = 2;
    public int Docker { get; set; } = 1;
    public int MongoDB { get; set; } = 1;
    public int Kubernetes { get; set; } = 0;
}

public class DefaultAnswers
{
    public string PossuiPermissaoTrabalho { get; set; } = "Sim";
    public string PossuiDeficiencia { get; set; } = "Não";
    public string NivelIngles { get; set; } = "Intermediário";
    public string FormacaoAcademica { get; set; } = "Engenharia de Software (Bacharelado)";
}

public class WorkHistory
{
    public string EmpresaAtual { get; set; } = "Mantran Tecnologias";
    public string CargoAtual { get; set; } = "Desenvolvedor de Software";
    public string PeriodoAtual { get; set; } = "jun. de 2025 - o momento (1 ano 5 meses)";
    public string LocalizacaoAtual { get; set; } = "Campinas, SP (No local)";
    public string AtividadesAtual { get; set; } = "Desenvolvimento de APIs REST, integrações entre sistemas, React, manutenção de legados em VB e Windows Forms, relatórios com Report Builder, TMS e WMS.";

    public string EmpresaAnterior { get; set; } = "Datalogística";
    public string CargoAnterior { get; set; } = "Desenvolvedor Full Stack";
    public string PeriodoAnterior { get; set; } = "out. de 2022 - mai. de 2025 (2 anos 8 meses)";
    public string LocalizacaoAnterior { get; set; } = "Campinas, SP (Híbrido)";
    public string AtividadesAnterior { get; set; } = "Manutenção e evolução do sistema TMS, suporte técnico, automação de processos internos, refatoração e migração de desktop para web.";

    public string FreelanceEnvioz { get; set; } = "Envioz (Desenvolvedor Back End, jun/2023 - jul/2023) - APIs REST C#, microsserviços, POO.";
    public string FreelanceRmPisos { get; set; } = "Rm Pisos de Borracha (Desenvolvedor Full Stack, ago/2022 - out/2022) - Site dinâmico .NET, ASP.NET, MySQL, Bootstrap, deploy web.";
}

public class EducationDetails
{
    public string Faculdade { get; set; } = "Anhanguera Educacional";
    public string CursoSuperior { get; set; } = "Bacharelado em Engenharia de Software (Computer Software Engineering)";
    public string PeriodoSuperior { get; set; } = "ago. de 2022 – dez. de 2025";

    public string EscolaTecnica { get; set; } = "Senac Brasil";
    public string CursoTecnico { get; set; } = "Técnico em Informática para Internet";
    public string PeriodoTecnico { get; set; } = "mar. de 2021 – ago. de 2022";
    public string DescricaoTecnico { get; set; } = "Desenvolvimento completo Web e Mobile com .NET, ASP.NET MVC, React-Native e SQL Server.";

    public string EnsinoMedio { get; set; } = "E.E Américo Belluomini Prof (2018 – 2020)";
}

