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
    public string SobreMim { get; set; } = "";

    [JsonPropertyName("SobreMimEN")]
    public string SobreMimEN { get; set; } = "";

    [JsonPropertyName("ResumoCurto")]
    public string ResumoCurto { get; set; } = "";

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
    public string EmpresaAtual { get; set; } = "";
    public string CargoAtual { get; set; } = "";
    public string PeriodoAtual { get; set; } = "";
    public string LocalizacaoAtual { get; set; } = "";
    public string AtividadesAtual { get; set; } = "";

    public string EmpresaAnterior { get; set; } = "";
    public string CargoAnterior { get; set; } = "";
    public string PeriodoAnterior { get; set; } = "";
    public string LocalizacaoAnterior { get; set; } = "";
    public string AtividadesAnterior { get; set; } = "";

    public string FreelanceEnvioz { get; set; } = "";
    public string FreelanceRmPisos { get; set; } = "";
}

public class EducationDetails
{
    public string Faculdade { get; set; } = "";
    public string CursoSuperior { get; set; } = "";
    public string PeriodoSuperior { get; set; } = "";

    public string EscolaTecnica { get; set; } = "";
    public string CursoTecnico { get; set; } = "";
    public string PeriodoTecnico { get; set; } = "";
    public string DescricaoTecnico { get; set; } = "";

    public string EnsinoMedio { get; set; } = "";
}

