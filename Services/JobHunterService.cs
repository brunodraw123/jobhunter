using System;



using System.Collections.Concurrent;



using System.Collections.Generic;



using System.IO;



using System.Linq;



using System.Text.Json;



using System.Text.RegularExpressions;



using System.Threading;



using System.Threading.Tasks;



using Microsoft.EntityFrameworkCore;



using Microsoft.Extensions.Configuration;



using Microsoft.Extensions.DependencyInjection;



using Microsoft.Playwright;



using JobHunterApp.Data;



using JobHunterApp.Models;







namespace JobHunterApp.Services;







public record HuntOptions(



    string TargetStack,



    string Platform,



    int MaxApplications,



    string Mode, // "CaptureOnly" or "Apply"



    string Scope = "All", // "All", "National", "International"



    string DatePosted = "all", // "all", "past24h", "pastWeek", "pastMonth"



    string? CustomQuery = null, // Query booleana personalizada / Super Filtro



    string? CustomSearchUrl = null, // Link direto / URL completa de busca (ex: sugestões do LinkedIn)

    int PageNumber = 1, // Página de busca do LinkedIn (1 = start=0, 2 = start=25, 3 = start=50, etc.)

    string? Label = null // Rótulo amigável para exibição nos logs da Fila de Pesquisa Geral



);







public record JobAnalysisResult(



    string Language,       // "EN" or "PT"



    string Stack,          // "DotNet_Backend", "DotNet_React", "DotNet_Angular"



    string CvFileName,     // e.g. "Bruno_Nascimento_CV_Fullstack_NET_React_EN.docx"



    int EnScore,



    int PtScore



);







public record EasyApplyResult(



    bool Success, 



    string CvFileName, 



    string CvFullPath, 



    string DetectedStack, 



    string DetectedLanguage, 



    int EnScore, 



    int PtScore,



    bool IsLocked = false,



    string? LockReason = null,



    bool WasDiscardedStack = false



);







public class JobHunterService



{



    private readonly IConfiguration _config;



    private readonly IServiceProvider _serviceProvider;



    private readonly DeepSeekService _deepSeekService;



    private readonly ConcurrentQueue<string> _logs = new();



    private const int MaxLogs = 160;



    private CancellationTokenSource? _cts;



    private CandidateProfile _candidateProfile = new();







    public bool IsRunning { get; private set; }







    public JobHunterService(IConfiguration config, IServiceProvider serviceProvider, DeepSeekService deepSeekService)



    {



        _config = config;



        _serviceProvider = serviceProvider;



        _deepSeekService = deepSeekService;



        CleanupOrphanPlaywrightProcesses();



        string recordingsDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "recordings");



        CleanTemporaryRecordings(recordingsDir);



        LoadCandidateProfile();



        AddLog("JobHunterService v2.0 inicializado com perfil persistente e submissão Easy Apply.");



        if (_deepSeekService.IsConfigured)



        {



            AddLog("🧠 [DEEPSEEK IA] Motor de inteligência artificial DeepSeek configurado e pronto para resolução de formulários!");



        }



    }







    private void LoadCandidateProfile()



    {



        try



        {



            string profileJsonPath = Path.Combine(AppContext.BaseDirectory, "candidate_profile.json");



            if (!File.Exists(profileJsonPath))



            {



                // Fallback para raiz do projeto



                profileJsonPath = Path.Combine(Directory.GetCurrentDirectory(), "candidate_profile.json");



            }







            if (File.Exists(profileJsonPath))



            {



                string json = File.ReadAllText(profileJsonPath);



                var loaded = JsonSerializer.Deserialize<CandidateProfile>(json);



                if (loaded != null)



                {



                    _candidateProfile = loaded;



                    AddLog($"[PERFIL] Carregado: {_candidateProfile.DadosPessoais.NomeCompleto} | Pretensão CLT: R$ {_candidateProfile.Expectativas.PretensaoSalarialCLT} | PJ: R$ {_candidateProfile.Expectativas.PretensaoSalarialPJ}");



                }



            }



        }



        catch (Exception ex)



        {



            AddLog($"[AVISO PERFIL] Usando perfil padrão. Detalhe: {ex.Message}");



        }



    }







    private static readonly object _fileLock = new();



    private static readonly string _logFilePath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "logs", "execution.log");







    public void AddLog(string message)



    {



        string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");



        string logEntry = $"[{DateTime.Now:HH:mm:ss}] {message}";



        string diskEntry = $"[{timestamp}] {message}{Environment.NewLine}";







        Console.WriteLine(logEntry);



        _logs.Enqueue(logEntry);



        while (_logs.Count > MaxLogs)



        {



            _logs.TryDequeue(out _);



        }







        // Gravação contínua estilo IIS no arquivo de log físico em disco



        try



        {



            lock (_fileLock)



            {



                string dir = Path.GetDirectoryName(_logFilePath)!;



                if (!Directory.Exists(dir))



                {



                    Directory.CreateDirectory(dir);



                }



                File.AppendAllText(_logFilePath, diskEntry, System.Text.Encoding.UTF8);



            }



        }



        catch { }



    }







    public static string GetLogFilePath() => _logFilePath;







    private volatile string? _pendingVerificationCode;



    public void SetVerificationCode(string code)



    {



        _pendingVerificationCode = code;



        AddLog($"📩 [CÓDIGO RECEBIDO] Código '{code}' recebido para injeção!");



    }







    public static void ClearLogFile()



    {



        try



        {



            lock (_fileLock)



            {



                string dir = Path.GetDirectoryName(_logFilePath)!;



                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);



                File.WriteAllText(_logFilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [SYSTEM] Log reiniciado pelo usuário.{Environment.NewLine}", System.Text.Encoding.UTF8);



            }



        }



        catch { }



    }







    public string[] GetRecentLogs() => _logs.ToArray();







    public void StopHunt()



    {



        if (IsRunning && _cts != null && !_cts.IsCancellationRequested)



        {



            AddLog("🛑 [COMANDO STOP] Interrupção solicitada! Cancelando automação...");



            _cts.Cancel();



            Task.Delay(1500).ContinueWith(_ => CleanupOrphanPlaywrightProcesses());



        }



        else



        {



            AddLog("[INFO] Nenhuma automação ativa para cancelar.");



            CleanupOrphanPlaywrightProcesses();



        }



    }







    public Task StartHuntAsync(HuntOptions options)



    {



        if (IsRunning)



        {



            AddLog("[AVISO] Uma automação já está ativa. Clique em PARAR se desejar abortar.");



            return Task.CompletedTask;



        }







        CleanupOrphanPlaywrightProcesses();







        IsRunning = true;



        _cts = new CancellationTokenSource();



        var token = _cts.Token;







        _ = Task.Run(async () =>



        {



            try



            {



                await ExecuteLiveHuntWorkflowAsync(options, token);



            }



            catch (OperationCanceledException)



            {



                AddLog("🛑 [STOP] Automação cancelada com sucesso pelo usuário.");



            }



            catch (Exception ex)



            {



                AddLog($"[ERRO EXCEÇÃO] {ex.Message}");



            }



            finally



            {



                IsRunning = false;



                _cts?.Dispose();



                _cts = null;



                CleanupOrphanPlaywrightProcesses();



                AddLog("Motor ocioso. Pronto para nova instrução.");



            }



        }, token);







        return Task.CompletedTask;



    }







    public Task StartBatchHuntAsync(List<HuntOptions> batch)
    {
        if (IsRunning)
        {
            AddLog("⚠️ A automação já está em execução no momento.");
            return Task.CompletedTask;
        }

        if (batch == null || batch.Count == 0)
        {
            AddLog("⚠️ A fila de Pesquisa Geral está vazia.");
            return Task.CompletedTask;
        }

        CleanupOrphanPlaywrightProcesses();

        IsRunning = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                AddLog($"🚀==============================================================🚀");
                AddLog($"🔥 [PESQUISA GERAL INICIADA] Total de {batch.Count} etapa(s) na fila de mapeamento/candidatura!");
                AddLog($"🚀==============================================================🚀");

                for (int i = 0; i < batch.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var opt = batch[i];
                    string stepTitle = !string.IsNullOrWhiteSpace(opt.Label)
                        ? opt.Label
                        : (!string.IsNullOrWhiteSpace(opt.CustomSearchUrl)
                            ? $"Link Direto ({opt.Platform})"
                            : $"{opt.Platform} | {opt.Scope} | {opt.TargetStack}");

                    AddLog($"📋--------------------------------------------------------------📋");
                    AddLog($"▶️ [ETAPA {i + 1}/{batch.Count}] Iniciando: {stepTitle} (Pág. {opt.PageNumber} | Limite: {opt.MaxApplications} | Modo: {opt.Mode})");
                    AddLog($"📋--------------------------------------------------------------📋");

                    try
                    {
                        await ExecuteLiveHuntWorkflowAsync(opt, token);
                        AddLog($"✅ [ETAPA {i + 1}/{batch.Count} CONCLUÍDA] {stepTitle}");
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception stepEx)
                    {
                        AddLog($"⚠️ [AVISO NA ETAPA {i + 1}/{batch.Count}] Erro em '{stepTitle}': {stepEx.Message}. Avançando para a próxima etapa da fila...");
                    }

                    if (i < batch.Count - 1)
                    {
                        CleanupOrphanPlaywrightProcesses();
                        AddLog($"⏳ Aguardando 4 segundos antes de iniciar a etapa {i + 2}/{batch.Count}...");
                        await Task.Delay(4000, token);
                    }
                }

                AddLog($"🏆==============================================================🏆");
                AddLog($"🎉 [PESQUISA GERAL FINALIZADA] Todas as {batch.Count} etapa(s) da fila foram processadas com sucesso!");
                AddLog($"🏆==============================================================🏆");
            }
            catch (OperationCanceledException)
            {
                AddLog("🛑 [STOP] Pesquisa Geral cancelada com sucesso pelo usuário.");
            }
            catch (Exception ex)
            {
                AddLog($"[ERRO EXCEÇÃO LOTE] {ex.Message}");
            }
            finally
            {
                IsRunning = false;
                _cts?.Dispose();
                _cts = null;
                CleanupOrphanPlaywrightProcesses();
                AddLog("Motor ocioso. Pronto para nova instrução.");
            }
        }, token);

        return Task.CompletedTask;
    }

    public Task<bool> RetryApplicationAsync(int applicationId)



    {



        if (IsRunning)



        {



            AddLog("[AVISO] Já existe uma automação ou candidatura em andamento. Aguarde a finalização ou clique em PARAR.");



            return Task.FromResult(false);



        }







        CleanupOrphanPlaywrightProcesses();







        IsRunning = true;



        _cts = new CancellationTokenSource();



        var token = _cts.Token;







        _ = Task.Run(async () =>



        {



            try



            {



                await ExecuteRetryWorkflowAsync(applicationId, token);



            }



            catch (OperationCanceledException)



            {



                AddLog("🛑 [STOP] Reaplicação cancelada pelo usuário.");



            }



            catch (Exception ex)



            {



                AddLog($"[ERRO REAPLICAÇÃO] {ex.Message}");



            }



            finally



            {



                IsRunning = false;



                _cts?.Dispose();



                _cts = null;



                CleanupOrphanPlaywrightProcesses();



                AddLog("Motor ocioso. Pronto para nova instrução.");



            }



        }, token);







        return Task.FromResult(true);



    }







    public Task<bool> RetryBatchApplicationsAsync(List<int> applicationIds)



    {



        if (IsRunning)



        {



            AddLog("[AVISO] Já existe uma automação ou candidatura em andamento. Aguarde a finalização ou clique em PARAR.");



            return Task.FromResult(false);



        }







        if (applicationIds == null || applicationIds.Count == 0)



        {



            AddLog("[AVISO] Nenhuma vaga selecionada para disparo em sequência.");



            return Task.FromResult(false);



        }







        CleanupOrphanPlaywrightProcesses();







        IsRunning = true;



        _cts = new CancellationTokenSource();



        var token = _cts.Token;







        _ = Task.Run(async () =>



        {



            try



            {



                await ExecuteBatchRetryWorkflowAsync(applicationIds, token);



            }



            catch (OperationCanceledException)



            {



                AddLog("🛑 [STOP] Disparo em sequência cancelado pelo usuário.");



            }



            catch (Exception ex)



            {



                AddLog($"[ERRO DISPARO EM SEQUÊNCIA] {ex.Message}");



            }



            finally



            {



                IsRunning = false;



                _cts?.Dispose();



                _cts = null;



                CleanupOrphanPlaywrightProcesses();



                AddLog("Motor ocioso. Pronto para nova instrução.");



            }



        }, token);







        return Task.FromResult(true);



    }







    public static bool HasDotNetOrCSharp(string title, string desc)



    {



        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(desc))



            return false;







        string fullContext = $"{title} {desc}".ToLowerInvariant();







        // 1. Regex abrangente cobrindo ecossistema .NET / C#



        string pattern = @"(\.net|dotnet|c#|csharp|c\s*sharp|asp\.net|aspnet|\bnet\s*(core|framework|\d+)\b|\bef\s*core\b|\bentity\s*framework\b|\blinq\b)";



        if (Regex.IsMatch(fullContext, pattern, RegexOptions.IgnoreCase))



            return true;







        // 2. Variações comuns sem regex como garantia absoluta



        if (fullContext.Contains(".net") ||



            fullContext.Contains("dotnet") ||



            fullContext.Contains("c#") ||



            fullContext.Contains("csharp") ||



            fullContext.Contains("c sharp") ||



            fullContext.Contains("asp.net") ||



            fullContext.Contains("aspnet") ||



            fullContext.Contains("net core") ||



            fullContext.Contains("net framework") ||



            fullContext.Contains("net 6") ||



            fullContext.Contains("net 7") ||



            fullContext.Contains("net 8") ||



            fullContext.Contains("net 9") ||



            fullContext.Contains("entity framework") ||



            fullContext.Contains("ef core"))



        {



            return true;



        }







        return false;
    }

    public static bool HasReactOrFrontend(string title, string desc)
    {
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(desc))
            return false;

        string fullContext = $"{title} {desc}".ToLowerInvariant();
        if (Regex.IsMatch(title, @"\breact\s*native\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(title, @"\breact(\.js|js)?\b(?!\s*native)", RegexOptions.IgnoreCase))
            return false;

        return Regex.IsMatch(fullContext, @"(\breact(\.js|js)?\b|\bfront[\s-]*end\b|\btypescript\b|\bnext\.?js\b)", RegexOptions.IgnoreCase);
    }

    private static bool IsPcdExclusive(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        return Regex.IsMatch(title, @"(exclusiv[ao].*(pcd|defici[êe]ncia)|vaga\s+afirmativa.*(pcd|defici[êe]ncia)|\bpcd\b.*exclusiv|\bpara\s+pessoas\s+com\s+defici[êe]ncia)", RegexOptions.IgnoreCase);
    }

    private static bool IsSeniorOrIntern(string title, bool allowSenior = false)



    {



        if (string.IsNullOrWhiteSpace(title)) return false;







        // 1. Estágio / Trainee / Intern sempre descartados



        string internPattern = @"\b(estágio|estagio|estagiário|estagiario|intern|internship|trainee|aprendiz)\b";



        if (Regex.IsMatch(title, internPattern, RegexOptions.IgnoreCase))



        {



            return true;



        }







        // 2. Cargos de alta liderança / arquitetura corporativa sempre descartados



        string leadershipPattern = @"\b(tech\s*lead|principal|staff|architect|arquiteto|director|diretor|gerente|head\s*of)\b";



        if (Regex.IsMatch(title, leadershipPattern, RegexOptions.IgnoreCase))



        {



            return true;



        }







        // 3. Verificar se é Sênior / Lead



        string seniorPattern = @"\b(senior|sênior|sr\b|sr\.|lead)\b";



        if (Regex.IsMatch(title, seniorPattern, RegexOptions.IgnoreCase))



        {



            // Se o título TAMBÉM menciona Pleno ou Mid (ex: Pleno/Sênior, Pleno-Sênior, Mid/Senior, Pleno ou Sênior, Pleno / Sr),



            // a vaga aceita profissionais de nível Pleno! NÃO descarta!



            string plenoMidPattern = @"\b(pleno|pl\b|pl\.|mid|mid-level|midlevel)\b";



            if (Regex.IsMatch(title, plenoMidPattern, RegexOptions.IgnoreCase))



            {



                return false; // Vaga mista Pleno/Sênior aceita com sucesso!



            }







            return !allowSenior; // Sênior puro -> descarta (exceto se permitido explicitamente por Link Salvo)



        }







        return false;



    }







    private static bool HasIncompatibleTechInTitle(string title)



    {



        string pattern = @"\b(python|django|flask|fastapi|java\b|spring|springboot|php\b|laravel|symfony|ruby|rails|golang|go\b|rust\b|flutter|swift|kotlin|android|ios|salesforce|sap\b|abap)\b";



        return Regex.IsMatch(title, pattern, RegexOptions.IgnoreCase);



    }







    private static bool IsGenericDevTitle(string title)



    {



        string pattern = @"\b(fullstack|full\s*stack|backend|back\s*end|software\s*engineer|desenvolvedor|programador|developer|engenheiro\s*de\s*software|web\s*developer)\b";



        return Regex.IsMatch(title, pattern, RegexOptions.IgnoreCase);



    }







    private static string NormalizeQuestionText(string text)



    {



        if (string.IsNullOrWhiteSpace(text)) return "";



        string norm = text.ToLowerInvariant();



        norm = norm.Replace("á", "a").Replace("à", "a").Replace("ã", "a").Replace("â", "a")



                   .Replace("é", "e").Replace("ê", "e")



                   .Replace("í", "i")



                   .Replace("ó", "o").Replace("õ", "o").Replace("ô", "o")



                   .Replace("ú", "u")



                   .Replace("ç", "c")



                   .Replace("ñ", "n")



                   .Replace("¿", "").Replace("?", "").Replace("*", "").Trim();



        return norm;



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







    public static JobAnalysisResult AnalyzeJob(string title, string desc, string company = "", string location = "")



    {



        string rawText = $"{title} {company} {location} {desc}".ToLowerInvariant();







        // 0. Limpeza de poluição de interface do LinkedIn (UI em PT-BR não pode contaminar vagas em inglês)



        string[] linkedInUiPhrases = {



            "candidatura simplificada", "mais de 100 candidaturas", "menos de 10 candidaturas",



            "para negócios", "minha rede", "conheça a equipe de contratação", "pessoas que você pode contatar",



            "anunciante da vaga", "enviar mensagem", "sobre a empresa", "avançar", "voltar", "revisar",



            "exibir mais", "nas últimas 24 horas", "avaliação de competências", "política de privacidade",



            "ver currículo", "status da candidatura", "candidatura enviada", "há 1 dia", "há 2 dias",



            "há 3 dias", "há 4 dias", "há 5 dias", "há 6 dias", "há 1 semana", "há 2 semanas", "há horas",



            "promovida por quem está contratando", "ainda não há estatísticas", "avaliando candidaturas"



        };







        string cleanText = rawText;



        foreach (var phrase in linkedInUiPhrases)



        {



            cleanText = cleanText.Replace(phrase, " ");



        }







        // Cortar seções de recomendações / vagas semelhantes se vazadas no container



        string[] recommendedCutoffs = {



            "vagas semelhantes", "similar jobs", "pessoas também viram", "people also viewed",



            "explore mais vagas", "explore similar jobs", "mais vagas de", "more jobs from"



        };



        foreach (var cutoff in recommendedCutoffs)



        {



            int cutoffIdx = cleanText.IndexOf(cutoff, StringComparison.OrdinalIgnoreCase);



            if (cutoffIdx != -1 && cutoffIdx > 80)



            {



                cleanText = cleanText.Substring(0, cutoffIdx);



            }



        }







        // 1. Análise do Título da Vaga (Sinal mais forte e determinante da intenção do recrutador)



        string titleNorm = title.ToLowerInvariant();



        bool titleIsBackend = titleNorm.Contains("backend") || titleNorm.Contains("back-end") || titleNorm.Contains("back end");



        bool titleIsReact = titleNorm.Contains("react") || titleNorm.Contains("next.js") || titleNorm.Contains("nextjs");



        bool titleIsAngular = titleNorm.Contains("angular");



        bool titleIsFullstack = titleNorm.Contains("fullstack") || titleNorm.Contains("full stack") || titleNorm.Contains("full-stack");







        int angularWeight = 0;



        int reactWeight = 0;



        int frontendGenericWeight = 0;



        int backendWeight = 0;







        string[] angularKeys = { "angular", "angularjs", "ng-", "rxjs" };



        string[] reactKeys = { "react", "reactjs", "react.js", "next.js", "nextjs", "redux" };



        string[] frontendGenericKeys = { "frontend", "front-end", "front end", "fullstack", "full stack", "full-stack", "javascript", "typescript", "html5", "css", "material-ui", "material ui", "mui", "ui developer", "web developer", "front developer" };



        string[] backendKeys = { "backend", "back-end", "back end", "c#", ".net", "dotnet", "csharp", "asp.net", "entity framework", "sql server", "sqlserver", "api", "rest api", "microserviços", "microservices" };







        foreach (var k in angularKeys) { if (cleanText.Contains(k)) angularWeight += 4; }



        foreach (var k in reactKeys) { if (cleanText.Contains(k)) reactWeight += 4; }



        foreach (var k in frontendGenericKeys) { if (cleanText.Contains(k)) frontendGenericWeight += 1; }



        foreach (var k in backendKeys) { if (cleanText.Contains(k)) backendWeight += 3; }







        if (titleIsBackend) backendWeight += 10;



        if (titleIsAngular) angularWeight += 10;



        if (titleIsReact) reactWeight += 10;



        if (titleIsFullstack) { reactWeight += 3; frontendGenericWeight += 3; }







        string stack = "DotNet_Backend";



        string baseCv = "Bruno_Nascimento_CV_NET_Backend.docx";







        // Regra de Decisão Infalível:



        if (titleIsBackend && !titleIsReact && !titleIsAngular)



        {



            // Vaga explicitamente Back-End no título: NUNCA enviar currículo Fullstack



            stack = "DotNet_Backend";



            baseCv = "Bruno_Nascimento_CV_NET_Backend.docx";



        }



        else if (angularWeight > reactWeight && angularWeight > 0 && (angularWeight > backendWeight || titleIsAngular))



        {



            stack = "DotNet_Angular";



            baseCv = "Bruno_Nascimento_CV_Fullstack_NET_Angular.docx";



        }



        else if (titleIsFullstack)



        {



            // Vaga Full Stack no título: prefere Angular se exigido, senão React



            if (angularWeight > reactWeight && angularWeight > 0)



            {



                stack = "DotNet_Angular";



                baseCv = "Bruno_Nascimento_CV_Fullstack_NET_Angular.docx";



            }



            else



            {



                stack = "DotNet_React";



                baseCv = "Bruno_Nascimento_CV_Fullstack_NET_React.docx";



            }



        }



        else if (reactWeight > 0 && reactWeight > angularWeight && (reactWeight >= backendWeight || titleIsReact))



        {



            stack = "DotNet_React";



            baseCv = "Bruno_Nascimento_CV_Fullstack_NET_React.docx";



        }



        else if (backendWeight >= (reactWeight + frontendGenericWeight))



        {



            stack = "DotNet_Backend";



            baseCv = "Bruno_Nascimento_CV_NET_Backend.docx";



        }



        else if (reactWeight > 0 || frontendGenericWeight > backendWeight)



        {



            stack = "DotNet_React";



            baseCv = "Bruno_Nascimento_CV_Fullstack_NET_React.docx";



        }



        else



        {



            stack = "DotNet_Backend";



            baseCv = "Bruno_Nascimento_CV_NET_Backend.docx";



        }







        // 2. Detecção Linguística Precisa via Frequência e Sinais Internacionais



        string[] enStopWords = { " the ", " and ", " with ", " for ", " you ", " our ", " that ", " this ", " from ", " have ", " will ", " your ", " are ", " we ", " is ", " in ", " to ", " of ", " on ", " as ", " about " };



        int enWordCount = 0;



        foreach (var sw in enStopWords)



        {



            enWordCount += CountWordOccurrences(cleanText, sw);



        }







        string[] ptStopWords = { " de ", " da ", " do ", " das ", " dos ", " em ", " para ", " com ", " que ", " não ", " uma ", " um ", " como ", " seus ", " sua ", " você ", " nosso ", " nossa ", " na ", " no " };



        int ptWordCount = 0;



        foreach (var sw in ptStopWords)



        {



            ptWordCount += CountWordOccurrences(cleanText, sw);



        }







        // Frases Corporativas em Inglês Definitivas (Aparecem EXCLUSIVAMENTE em anúncios em inglês)



        string[] definitiveEnPhrases = {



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



        int definitiveEnMatches = 0;



        foreach (var phrase in definitiveEnPhrases)



        {



            if (cleanText.Contains(phrase)) definitiveEnMatches++;



        }







        string[] enKeywords = {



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



        int enKeywordScore = (definitiveEnMatches * 8);



        foreach (var kw in enKeywords)



        {



            if (cleanText.Contains(kw)) enKeywordScore += 3;



        }







        string[] ptKeywords = {



            "requisitos", "responsabilidades", "qualificações", "qualificacoes",



            "experiência em", "experiência com", "experiencia em", "experiencia com",



            "estamos buscando", "sobre a vaga", "habilidades", "diferencial", "diferenciais",



            "desenvolvedor", "desenvolvedora", "benefícios", "beneficios", "atuação", "atuacao",



            "contratação", "contratacao", "vale refeição", "vale transporte", "plano de saúde",



            "nosso time", "faça parte", "conhecimento em", "atividades", "formação", "superior completo",



            "regime clt", "regime pj"



        };



        int ptKeywordScore = 0;



        foreach (var kw in ptKeywords)



        {



            if (cleanText.Contains(kw)) ptKeywordScore += 3;



        }







        // 3. Indicadores de Contratação Internacional e Empresas Globais (ex: Hyqoo / GeorgiaTEK / Turing / LATAM)



        bool isInternationalContext =



            cleanText.Contains("hyqoo") ||



            cleanText.Contains("georgiatek") ||



            cleanText.Contains("turing") ||



            cleanText.Contains("bairesdev") ||



            cleanText.Contains("crossover") ||



            cleanText.Contains("epam") ||



            cleanText.Contains("globant") ||



            cleanText.Contains("encora") ||



            cleanText.Contains("avenue code") ||



            cleanText.Contains("wizeline") ||



            cleanText.Contains("cognizant") ||



            cleanText.Contains("infosys") ||



            cleanText.Contains("américa latina") ||



            cleanText.Contains("america latina") ||



            cleanText.Contains("latin america") ||



            cleanText.Contains("latam") ||



            cleanText.Contains("remote (brazil)") ||



            cleanText.Contains("remote (latam)") ||



            cleanText.Contains("fluent english") ||



            cleanText.Contains("advanced english") ||



            cleanText.Contains("bilingual") ||



            cleanText.Contains("usd") ||



            cleanText.Contains("contractor") ||



            cleanText.Contains("b2b");







        int enTotalScore = (enWordCount * 2) + enKeywordScore + (isInternationalContext ? 20 : 0);



        int ptTotalScore = (ptWordCount * 2) + ptKeywordScore;







        bool isEnglish = enTotalScore > ptTotalScore 



            || definitiveEnMatches >= 2 



            || (definitiveEnMatches >= 1 && enWordCount >= 2)



            || (isInternationalContext && ptKeywordScore <= 8);



        string language = isEnglish ? "EN" : "PT";







        string cvFileName = isEnglish ? baseCv.Replace(".docx", "_EN.docx") : baseCv;







        return new JobAnalysisResult(language, stack, cvFileName, enTotalScore, ptTotalScore);



    }







    private async Task ExecuteLiveHuntWorkflowAsync(HuntOptions options, CancellationToken ct)



    {



        LoadCandidateProfile();

        int pageNum = options.PageNumber > 1 ? options.PageNumber : 1;



        if (!string.IsNullOrWhiteSpace(options.CustomQuery))



        {



            AddLog($"🚀 MODO AUTENTICADO: {options.Platform} | ⚡ SUPER FILTRO BOOLEANO ATIVADO | Limite: {options.MaxApplications} vaga(s)");



            AddLog($"   🔍 Query: {options.CustomQuery}");



        }



        else



        {



            AddLog($"🚀 MODO AUTENTICADO: {options.Platform} | Stack: {options.TargetStack} | Escopo: {options.Scope} | Data: {options.DatePosted} | Limite: {options.MaxApplications} vaga(s) | Filtro: [Pleno N1 / Júnior N3]");



        }







        string cvDir = _config["JobHunter:CvDirectory"] ?? Path.Combine(Directory.GetCurrentDirectory(), "CVs");



        bool headless = _config.GetValue<bool>("JobHunter:Headless", false);



        int slowMo = _config.GetValue<int>("JobHunter:SlowMoMs", 60);







        ct.ThrowIfCancellationRequested();







        using var playwright = await Playwright.CreateAsync();







        string stateFile = options.Platform == "Indeed" ? "indeed_state.json" : "linkedin_state.json";



        string statePath = Path.Combine(AppContext.BaseDirectory, stateFile);



        if (!File.Exists(statePath))



        {



            string localState = Path.Combine(Directory.GetCurrentDirectory(), stateFile);



            if (File.Exists(localState)) statePath = localState;



        }



        AddLog($"[PLAYWRIGHT] Inicializando Chromium visível na tela para {options.Platform}...");







        string recordingsDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "recordings");



        if (!Directory.Exists(recordingsDir))



        {



            Directory.CreateDirectory(recordingsDir);



        }







        IBrowser? browser = null;



        IBrowserContext? context = null;



        IPage? page = null;







        try



        {



            bool enableVideo = _config.GetValue<bool>("JobHunter:EnableVideoRecording", false);



            browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions



            {



                Headless = false,



                SlowMo = slowMo,



                Args = new[]



                {



                    "--disable-blink-features=AutomationControlled",



                    "--start-maximized",



                    "--no-sandbox",



                    "--disable-infobars",



                    "--disable-dev-shm-usage",



                    "--disable-background-networking",



                    "--disable-default-apps",



                    "--disable-extensions",



                    "--disable-sync",



                    "--disable-translate",



                    "--renderer-process-limit=4"



                }



            });







            var contextOptions = new BrowserNewContextOptions



            {



                ViewportSize = new ViewportSize { Width = 1440, Height = 900 },



                UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",



                Locale = "pt-BR",



                TimezoneId = "America/Sao_Paulo"



            };







            if (enableVideo)



            {



                contextOptions.RecordVideoDir = recordingsDir;



                contextOptions.RecordVideoSize = new() { Width = 1280, Height = 720 };



            }







            if (File.Exists(statePath))



            {



                contextOptions.StorageStatePath = statePath;



                AddLog($"[SESSÃO] Carregando cookies e sessão salvos em {stateFile}...");



            }







            context = await browser.NewContextAsync(contextOptions);







        // Injeção de Camuflagem Anti-Detecção (Stealth)



        await context.AddInitScriptAsync(@"() => {



            // 1. Ocultar o flag navigator.webdriver



            Object.defineProperty(navigator, 'webdriver', {



                get: () => undefined



            });







            // 2. Mock do window.chrome para imitar navegador Google Chrome real



            window.chrome = {



                app: { isInstalled: false },



                webstore: { onInstallStageChanged: {}, onDownloadProgress: {} },



                runtime: {



                    PlatformOs: { MAC: 'mac', WIN: 'win', ANDROID: 'android', CROS: 'cros', LINUX: 'linux', OPENBSD: 'openbsd' },



                    PlatformArch: { ARM: 'arm', X86_32: 'x86-32', X86_64: 'x86-64' },



                    PlatformNaclArch: { ARM: 'arm', X86_32: 'x86-32', X86_64: 'x86-64' },



                    OnInstalledReason: { INSTALL: 'install', UPDATE: 'update', CHROME_UPDATE: 'chrome_update', SHARED_MODULE_UPDATE: 'shared_module_update' },



                    OnRestartRequiredReason: { APP_UPDATE: 'app_update', OS_UPDATE: 'os_update', PERIODIC: 'periodic' }



                }



            };







            // 3. Mock de plugins realistas do Chrome



            Object.defineProperty(navigator, 'plugins', {



                get: () => [



                    { name: 'PDF Viewer', filename: 'internal-pdf-viewer', description: 'Portable Document Format' },



                    { name: 'Chrome PDF Viewer', filename: 'internal-pdf-viewer', description: 'Portable Document Format' },



                    { name: 'Chromium PDF Viewer', filename: 'internal-pdf-viewer', description: 'Portable Document Format' }



                ]



            });







            // 4. Mock de linguagens padrão



            Object.defineProperty(navigator, 'languages', {



                get: () => ['pt-BR', 'pt', 'en-US', 'en']



            });







            // 5. Corrigir permissão de notificações



            if (window.navigator.permissions) {



                const originalQuery = window.navigator.permissions.query;



                window.navigator.permissions.query = (parameters) => (



                    parameters && parameters.name === 'notifications' ?



                        Promise.resolve({ state: Notification.permission }) :



                        originalQuery(parameters)



                );



            }



        }");



        AddLog("🛡️ [STEALTH] Camuflagem anti-detecção ativada (navigator.webdriver oculto, Chrome mock & User-Agent real).");







        page = await context.NewPageAsync();







        // 1. CHECAGEM DE AUTENTICAÇÃO DO LINKEDIN



        if (options.Platform == "LinkedIn")



        {



            AddLog("🔍 [AUTENTICAÇÃO] Verificando sessão do LinkedIn...");



            try



            {



                await page.GotoAsync("https://www.linkedin.com/feed/", new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 25000 });



            }



            catch (Exception ex)



            {



                AddLog($"[AVISO REDE] {ex.Message}");



            }







            bool isLoggedIn = page.Url.Contains("/feed") || page.Url.Contains("/jobs") || page.Url.Contains("/in/");



            if (!isLoggedIn)



            {



                try



                {



                    var navElement = await page.WaitForSelectorAsync(".global-nav__me, nav.global-nav, #global-nav-search, .feed-identity-module", new() { Timeout = 4000 });



                    isLoggedIn = (navElement != null);



                }



                catch { }



            }







            if (!isLoggedIn)



            {



                AddLog("⚠️ [LOGIN NECESSÁRIO] A janela do Chromium abriu na tela do LinkedIn.");







                try



                {



                    AddLog("🌐 Acessando tela oficial de login do LinkedIn...");



                    await page.GotoAsync("https://www.linkedin.com/login", new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 20000 });



                    await Task.Delay(2000, ct);







                    AddLog($"[STATUS PÁGINA] URL: {page.Url} | Título: '{await page.TitleAsync()}'");







                    // Tratar eventual banner de cookies / LGPD



                    try



                    {



                        var cookieBtn = page.Locator("button:has-text('Aceitar'), button:has-text('Accept'), button[action-type='ACCEPT'], button#artdeco-global-alert-action").First;



                        if (await cookieBtn.IsVisibleAsync())



                        {



                            await cookieBtn.ClickAsync();



                            AddLog("[LGPD] Banner de cookies aceito.");



                            await Task.Delay(1000, ct);



                        }



                    }



                    catch { }







                    // Localizar campos VISÍVEIS (o LinkedIn insere um input oculto antes do visível)



                    var usernameInput = page.Locator("input[type='email']:visible, input[name='session_key']:visible, #username:visible, input[autocomplete='username']:visible").First;



                    if (!await usernameInput.IsVisibleAsync())



                    {



                        usernameInput = page.GetByLabel("E-mail ou telefone");



                    }







                    await usernameInput.WaitForAsync(new() { Timeout = 10000 });







                    if (!string.IsNullOrEmpty(_candidateProfile.DadosPessoais.Email))



                    {



                        await usernameInput.FillAsync(_candidateProfile.DadosPessoais.Email);



                        AddLog($"🤖 [AUTO-LOGIN] E-mail ({_candidateProfile.DadosPessoais.Email}) preenchido com sucesso!");



                        await Task.Delay(600, ct);



                    }







                    // Se a senha estiver configurada no candidate_profile.json, preenche e clica em Entrar



                    if (!string.IsNullOrWhiteSpace(_candidateProfile.DadosPessoais.SenhaLinkedIn))



                    {



                        var passwordInput = page.Locator("input[type='password']:visible, input[name='session_password']:visible, #password:visible").First;



                        if (!await passwordInput.IsVisibleAsync())



                        {



                            passwordInput = page.GetByLabel("Senha");



                        }







                        await passwordInput.WaitForAsync(new() { Timeout = 6000 });



                        await passwordInput.FillAsync(_candidateProfile.DadosPessoais.SenhaLinkedIn);



                        AddLog("🤖 [AUTO-LOGIN] Senha preenchida com sucesso! Submetendo formulário...");



                        await Task.Delay(600, ct);







                        // 1. Pressionar Enter diretamente no campo de senha (método humano mais infalível)



                        await passwordInput.PressAsync("Enter");



                        AddLog("🚀 [LOGIN ENVIADO] Tecla 'Enter' pressionada no formulário de login.");



                        await Task.Delay(2500, ct);







                        // 2. Se por ventura a página ainda for a mesma de login, clicar no botão específico do FORMULÁRIO (não no botão da Microsoft)



                        if (page.Url.Contains("/login"))



                        {



                            var submitBtn = page.Locator("form button[type='submit']:visible, button[data-litms-control-urn*='login']:visible").First;



                            if (!await submitBtn.IsVisibleAsync())



                            {



                                submitBtn = page.GetByRole(AriaRole.Button, new() { Name = "Entrar", Exact = true });



                            }







                            if (await submitBtn.IsVisibleAsync())



                            {



                                await submitBtn.ClickAsync();



                                AddLog("🚀 [CLIQUE SUBMISSÃO] Botão 'Entrar' do formulário clicado.");



                            }



                        }







                        await Task.Delay(4000, ct);







                        // Tirar screenshot imediato pós-clique para diagnóstico



                        try



                        {



                            await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "login_screen.png") });



                        }



                        catch { }







                        AddLog($"[PÓS-LOGIN] URL: {page.Url} | Título: '{await page.TitleAsync()}'");







                        // Verificar se o LinkedIn exibiu mensagem de erro na tela



                        try



                        {



                            var alertMsg = page.Locator("div[role='alert'], .alert-content, #error-for-password, #error-for-username, p.form__label--error").First;



                            if (await alertMsg.IsVisibleAsync())



                            {



                                string msg = (await alertMsg.InnerTextAsync()).Trim();



                                AddLog($"🚨 [RESPOSTA DO LINKEDIN] '{msg}'");



                            }



                        }



                        catch { }



                    }



                    else



                    {



                        AddLog("👉 Por favor, digite sua senha na janela do Chromium e clique em 'Entrar'. O robô aguarda até 5 minutos...");



                    }



                }



                catch (Exception ex)



                {



                    AddLog($"[AVISO FORMULÁRIO LOGIN] {ex.Message}");



                    try



                    {



                        await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "login_screen.png") });



                        AddLog("[SCREENSHOT] Captura de tela salva para diagnóstico em /login_screen.png.");



                    }



                    catch { }



                }







                var startTime = DateTime.UtcNow;



                int loopCycle = 0;



                while (!isLoggedIn && (DateTime.UtcNow - startTime).TotalMinutes < 5)



                {



                    ct.ThrowIfCancellationRequested();



                    loopCycle++;







                    try



                    {



                        if (page.Url.Contains("/feed") || page.Url.Contains("/jobs") || page.Url.Contains("/in/"))



                        {



                            isLoggedIn = true;



                            break;



                        }







                        var navElement = await page.WaitForSelectorAsync(".global-nav__me, nav.global-nav, #global-nav-search, .feed-identity-module", new() { Timeout = 2500 });



                        if (navElement != null)



                        {



                            isLoggedIn = true;



                            break;



                        }







                        if (page.Url.Contains("/checkpoint") || page.Url.Contains("/challenge") || page.Url.Contains("/uas/"))



                        {



                            AddLog($"⚠️ [CHALLENGE DETECTADO] URL: {page.Url}");



                            AddLog("👉 O LinkedIn solicitou verificação de segurança (SMS ou desafio). Você pode abrir a imagem em http://localhost:5000/login_screen.png");



                            await Task.Delay(4000, ct);



                        }







                        if (loopCycle % 5 == 0)



                        {



                            AddLog($"⏳ [STATUS NAVEGADOR] URL: {page.Url} | Título: '{await page.TitleAsync()}'");



                            await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "login_screen.png") });



                        }



                    }



                    catch { }



                    await Task.Delay(2000, ct);



                }







                if (!isLoggedIn)



                {



                    AddLog("❌ [TIMEOUT] Tempo de espera de login esgotado (5 min). Por favor, inicie novamente quando estiver logado.");



                    await browser.CloseAsync();



                    return;



                }







                AddLog("🎉 [LOGIN DETECTADO] Sessão de Bruno autenticada com sucesso!");



                try



                {



                    await context.StorageStateAsync(new BrowserContextStorageStateOptions { Path = statePath });



                    AddLog("💾 [SESSÃO SALVA] Cookies e tokens de login salvos permanentemente em linkedin_state.json!");



                }



                catch (Exception ex)



                {



                    AddLog($"[AVISO STORAGE] {ex.Message}");



                }



            }



            else



            {



                AddLog("✅ [SESSÃO ATIVA] Você já está autenticado no LinkedIn como Bruno Nascimento!");



            }







            // Garantir que a interface do LinkedIn esteja em Português (reverter se ficou em árabe pelo teste anterior)



            try



            {



                var htmlLang = await page.EvaluateAsync<string>("() => document.documentElement.lang || ''");



                if (htmlLang.StartsWith("ar", StringComparison.OrdinalIgnoreCase))



                {



                    AddLog("🔄 [CORREÇÃO IDIOMA] Detectado idioma árabe na sessão. Restaurando para Português...");



                    await page.EvaluateAsync(@"() => {



                        const sel = document.querySelector('#global-footer-compact-language-select');



                        if (sel) {



                            const opt = Array.from(sel.options).find(o => o.value.includes('pt') || o.text.includes('Português') || o.text.includes('Portuguese'));



                            if (opt) {



                                sel.value = opt.value;



                                sel.dispatchEvent(new Event('change', { bubbles: true }));



                            }



                        }



                    }");



                    await Task.Delay(1500, ct);



                }



            }



            catch { }



        }



        else if (options.Platform == "Indeed")



        {



            AddLog("🔍 [AUTENTICAÇÃO] Verificando sessão do Indeed...");



            string indeedBaseUrl = options.Scope == "International" ? "https://www.indeed.com" : "https://br.indeed.com";



            try



            {



                await page.GotoAsync(indeedBaseUrl, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 25000 });



            }



            catch (Exception ex)



            {



                AddLog($"[AVISO REDE INDEED] {ex.Message}");



            }







            bool isLoggedIn = false;



            try



            {



                var accountEl = await page.WaitForSelectorAsync("button#account-menu-button, button[data-testid='account-menu'], a[href*='/account'], a[href*='/profile'], [data-testid='user-avatar'], [data-testid='AccountMenu']", new() { Timeout = 4000 });



                if (accountEl != null) isLoggedIn = true;



            }



            catch { }







            if (!isLoggedIn)



            {



                try



                {



                    isLoggedIn = await page.EvaluateAsync<bool>(@"() => {



                        return !document.querySelector('a[href*=""secure.indeed.com/account/login""], a[href*=""secure.indeed.com/auth""], a[data-gnav-element-name=""sign-in""]') &&



                               !!document.querySelector('button#account-menu-button, [data-testid=""account-menu""], a[href*=""/account""], a[href*=""/profile""], [data-testid=""user-avatar""]');



                    }");



                }



                catch { }



            }







            if (!isLoggedIn)



            {



                AddLog("⚠️ [LOGIN NECESSÁRIO - INDEED] A janela do Chromium abriu na tela do Indeed.");







                try



                {



                    AddLog("🌐 Acessando tela oficial de login do Indeed...");



                    await page.GotoAsync("https://secure.indeed.com/auth", new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 25000 });



                    FocusBrowserWindow();



                    await Task.Delay(2000, ct);







                    // 1. Tratar banner de cookies / LGPD do Indeed



                    try



                    {



                        var cookieBtn = page.Locator("#onetrust-accept-btn-handler, button:has-text('Aceitar todos os cookies'), button:has-text('Accept all cookies'), button:has-text('Aceitar cookies')").First;



                        if (await cookieBtn.IsVisibleAsync())



                        {



                            await cookieBtn.ClickAsync();



                            AddLog("🍪 [LGPD INDEED] Banner de cookies aceito com sucesso.");



                            await Task.Delay(1000, ct);



                        }



                    }



                    catch { }







                    // 2. DIGITACAO INTELIGENTE DO E-MAIL DE BRUNO (com digitacao sequencial humana)



                    var emailInput = page.Locator("input[type='email']:visible, input#ifl-InputFormField-3:visible, input[name='__email']:visible, input#login-email-input:visible").First;



                    if (await emailInput.IsVisibleAsync())



                    {



                        await emailInput.ClickAsync();



                        await Task.Delay(300, ct);



                        await emailInput.FillAsync("");



                        await Task.Delay(200, ct);



                        await emailInput.PressSequentiallyAsync(_candidateProfile.DadosPessoais.Email, new() { Delay = 45 });



                        AddLog($"🤖 [AUTO-LOGIN INDEED] E-mail '{_candidateProfile.DadosPessoais.Email}' digitado com sucesso!");



                        await Task.Delay(1000, ct);







                        // 1. Pressionar Enter no campo de e-mail (a forma mais nativa e direta de submeter o formulário)



                        await emailInput.PressAsync("Enter");



                        AddLog("🚀 [LOGIN INDEED] Tecla 'Enter' pressionada para avançar...");



                        await Task.Delay(2500, ct);







                        // 2. Se o formulário de e-mail ainda estiver visível, clicar no botão EXATO 'Continuar' (que NÃO seja 'Continuar com o Google')



                        var exactSubmitBtn = page.GetByRole(AriaRole.Button, new() { Name = "Continuar", Exact = true });



                        if (await exactSubmitBtn.IsVisibleAsync())



                        {



                            await exactSubmitBtn.ClickAsync();



                            AddLog("🚀 [LOGIN INDEED] Botão exato 'Continuar' clicado.");



                            await Task.Delay(2500, ct);



                        }



                    }







                    // 3. CLIQUE AUTOMATICO EM 'Acessar com um codigo' (se a tela ja avancou)



                    try



                    {



                        var codeLink = page.Locator("a:has-text('Acessar com um código'), button:has-text('Acessar com um código'), a:has-text('código'), button:has-text('código')").First;



                        if (await codeLink.IsVisibleAsync())



                        {



                            AddLog("📬 [CÓDIGO SOLICITADO] Clicando automaticamente em 'Acessar com um código'...");



                            await codeLink.ClickAsync();



                            await Task.Delay(2000, ct);



                            AddLog($"📨 [CÓDIGO ENVIADO] Código de 6 números enviado para o seu e-mail ({_candidateProfile.DadosPessoais.Email})!");



                            AddLog("👉 Digite os 6 números na janela do navegador para concluir.");



                        }



                    }



                    catch { }







                    FocusBrowserWindow();



                }



                catch (Exception ex)



                {



                    AddLog($"[AVISO LOGIN INDEED] {ex.Message}");



                }







                AddLog("👉 O robô está gerenciando o login. Conclua na janela do navegador aberta (digitando o código de 6 números do Gmail ou clicando em Continuar com o Google).");



                var startTime = DateTime.UtcNow;



                int loopCycle = 0;



                while (!isLoggedIn && (DateTime.UtcNow - startTime).TotalMinutes < 5)



                {



                    ct.ThrowIfCancellationRequested();



                    loopCycle++;







                    try



                    {



                        if (page.Url.Contains("/auth") || page.Url.Contains("/login"))



                        {



                            // A) Se a tela de e-mail ainda estiver visível (não avançou), re-pressiona Enter ou clica Continuar



                            var emailInputStillThere = page.Locator("input[type='email']:visible").First;



                            if (await emailInputStillThere.IsVisibleAsync())



                            {



                                var exactSubmit = page.GetByRole(AriaRole.Button, new() { Name = "Continuar", Exact = true });



                                if (await exactSubmit.IsVisibleAsync())



                                {



                                    await exactSubmit.ClickAsync();



                                }



                                else



                                {



                                    await emailInputStillThere.PressAsync("Enter");



                                }



                                await Task.Delay(2500, ct);



                            }







                            // B) Re-verificar e clicar em 'Acessar com um codigo' se o card com esse link apareceu



                            var codeLinkRepeat = page.Locator("a:has-text('Acessar com um código'), button:has-text('Acessar com um código')").First;



                            if (await codeLinkRepeat.CountAsync() > 0 && await codeLinkRepeat.IsVisibleAsync())



                            {



                                AddLog("📬 [CÓDIGO SOLICITADO] Clicando em 'Acessar com um código'...");



                                await codeLinkRepeat.ClickAsync(new() { Timeout = 2000 });



                                AddLog($"📨 [CÓDIGO ENVIADO] Código de 6 números enviado para o seu e-mail ({_candidateProfile.DadosPessoais.Email})!");



                                AddLog("👉 DIGITE OS 6 NÚMEROS DO GMAIL NA JANELA DO CHROMIUM!");



                                try { if (OperatingSystem.IsWindows()) Console.Beep(900, 300); } catch { }



                                FocusBrowserWindow();



                                await Task.Delay(2500, ct);



                            }







                            // C) Detectar se a tela ja esta solicitando o codigo de 6 digitos



                            var codeInput = page.Locator("input[type='tel']:visible, input[name*='code' i]:visible, input[aria-label*='código' i]:visible, input[placeholder*='código' i]:visible, input[id*='InputFormField']:visible").First;



                            if (await codeInput.CountAsync() > 0 && await codeInput.IsVisibleAsync())



                            {



                                if (File.Exists("code.txt"))



                                {



                                    try



                                    {



                                        string fc = File.ReadAllText("code.txt").Trim();



                                        if (!string.IsNullOrEmpty(fc))



                                        {



                                            _pendingVerificationCode = fc;



                                            File.Delete("code.txt");



                                        }



                                    }



                                    catch { }



                                }







                                if (!string.IsNullOrWhiteSpace(_pendingVerificationCode))



                                {



                                    string codeToType = _pendingVerificationCode.Trim();



                                    _pendingVerificationCode = null;



                                    AddLog($"🔑 [INSERINDO CÓDIGO] Digitando os 6 dígitos '{codeToType}' no formulário do Indeed...");



                                    await codeInput.ClickAsync();



                                    await codeInput.FillAsync("");



                                    await Task.Delay(200, ct);



                                    await codeInput.PressSequentiallyAsync(codeToType, new() { Delay = 60 });



                                    await Task.Delay(1500, ct);







                                    var submitCodeBtn = page.Locator("button[type='submit']:visible, button:has-text('Acessar'):visible, button:has-text('Continuar'):visible").First;



                                    if (await submitCodeBtn.IsVisibleAsync())



                                    {



                                        await submitCodeBtn.ClickAsync();



                                        AddLog("🚀 [LOGIN INDEED] Botão 'Acessar' clicado com o código!");



                                    }



                                    else



                                    {



                                        await codeInput.PressAsync("Enter");



                                        AddLog("🚀 [LOGIN INDEED] Tecla 'Enter' pressionada para validar o código...");



                                    }



                                    await Task.Delay(3500, ct);



                                }



                                else if (loopCycle % 4 == 0)



                                {



                                    AddLog($"🔢 [AGUARDANDO CÓDIGO] O Indeed enviou o código para o e-mail {_candidateProfile.DadosPessoais.Email}. Digite os 6 dígitos no painel ou informe ao assistente!");



                                    FocusBrowserWindow();



                                }



                            }



                        }







                        // D) Tratar tela pós-login (postauthfunnel / passkey / chave de acesso)



                        foreach (var p in context.Pages)



                        {



                            try



                            {



                                if (p.Url.Contains("postauthfunnel"))



                                {



                                    var notNowBtn = p.Locator("button:has-text('Agora não'), a:has-text('Agora não'), button:has-text('Not now'), a:has-text('Not now'), button:has-text('Pular')").First;



                                    if (await notNowBtn.IsVisibleAsync())



                                    {



                                        AddLog("⏩ [PÓS-LOGIN] Clicando em 'Agora não' na tela de chave de acesso (passkey)...");



                                        await notNowBtn.ClickAsync();



                                        await Task.Delay(2000, ct);



                                    }



                                    page = p;



                                    isLoggedIn = true;



                                    break;



                                }



                            }



                            catch { }



                        }







                        if (isLoggedIn) break;







                        // E) Verificar se logou com sucesso em QUALQUER página aberta no contexto



                        foreach (var p in context.Pages)



                        {



                            try



                            {



                                if (p.Url.Contains("indeed.com") && !p.Url.Contains("/auth") && !p.Url.Contains("/login") && !p.Url.Contains("account/login"))



                                {



                                    var acc = await p.WaitForSelectorAsync("button#account-menu-button, button[data-testid='account-menu'], a[href*='/account'], a[href*='/profile'], [data-testid='user-avatar'], [data-gnav-element-name='profile'], button[aria-label*='conta' i], button[aria-label*='perfil' i], button[aria-label*='account' i]", new() { Timeout = 1500 });



                                    if (acc != null)



                                    {



                                        page = p;



                                        isLoggedIn = true;



                                        break;



                                    }







                                    bool noSignInBtn = await p.EvaluateAsync<bool>(@"() => {



                                        return !document.querySelector('a[data-gnav-element-name=""sign-in""], a[href*=""secure.indeed.com/auth""], a[href*=""secure.indeed.com/account/login""]');



                                    }");



                                    if (noSignInBtn && p.Url.Contains("indeed.com"))



                                    {



                                        page = p;



                                        isLoggedIn = true;



                                        break;



                                    }



                                }



                            }



                            catch { }



                        }







                        if (isLoggedIn) break;



                    }



                    catch { }







                    if (loopCycle % 5 == 0)



                    {



                        AddLog($"⏳ [AGUARDANDO LOGIN INDEED] URL: {page.Url} | Título: '{await page.TitleAsync()}'");



                        try



                        {



                            await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "login_screen.png") });



                        }



                        catch { }



                    }



                    await Task.Delay(2000, ct);



                }







                if (!isLoggedIn)



                {



                    AddLog("❌ [TIMEOUT] Tempo de espera de login no Indeed esgotado (5 min).");



                    await browser.CloseAsync();



                    return;



                }







                AddLog("🎉 [LOGIN INDEED SUCESSO] Sessão de Bruno autenticada com sucesso!");



                try



                {



                    await context.StorageStateAsync(new BrowserContextStorageStateOptions { Path = statePath });



                    string localStatePath = Path.Combine(Directory.GetCurrentDirectory(), "indeed_state.json");



                    if (localStatePath != statePath)



                    {



                        await context.StorageStateAsync(new BrowserContextStorageStateOptions { Path = localStatePath });



                    }



                    AddLog("💾 [SESSÃO SALVA] Cookies e tokens do Indeed salvos permanentemente em indeed_state.json!");



                }



                catch (Exception ex)



                {



                    AddLog($"[AVISO STORAGE INDEED] {ex.Message}");



                }



            }



            else



            {



                AddLog("✅ [SESSÃO ATIVA] Você já está autenticado no Indeed!");



            }



        }







        List<ScrapedJob> candidateJobs = new();







        try



        {



            if (options.Platform == "LinkedIn")



            {



                candidateJobs = await ScrapeLinkedInLiveAsync(page, options, ct);



            }



            else



            {



                candidateJobs = await ScrapeIndeedLiveAsync(page, options, ct);



            }



        }



        catch (OperationCanceledException)



        {



            throw;



        }



        catch (Exception ex)



        {



            AddLog($"[AVISO RASPAGEM] {ex.Message}. Carregando vagas verificadas...");



            candidateJobs = GetVerifiedRealJobs(options.Platform);



        }







        if (!candidateJobs.Any())
        {
            if (options.Mode == "Simulation")
            {
                AddLog("[INFO] Modo Simulação: carregando lote verificado de vagas abertas...");
                candidateJobs = GetVerifiedRealJobs(options.Platform);
            }
            else
            {
                AddLog("⚠️ [BUSCA SEM RESULTADOS] Nenhuma vaga Easy Apply elegível foi encontrada nesta consulta ao vivo.");
            }
        }







        using var scope = _serviceProvider.CreateScope();



        var db = scope.ServiceProvider.GetRequiredService<JobHunterDbContext>();







        // 2. FILTRO ANTI-SÊNIOR, ANTI-ESTÁGIO E DEDUPLICAÇÃO VIA BANCO DE DADOS



        var processedApps = await db.JobApplications



            .Where(j => j.Status == "Candidatada" || j.Status == "Requer Revisão" || j.Status == "Revisado" || j.Status == "Trancada")



            .Select(j => new { j.ExternalJobId, j.JobUrl, j.Status, j.Company, j.JobTitle })



            .ToListAsync(ct);







        bool IsAlreadyProcessed(ScrapedJob j)



        {



            return processedApps.Any(p =>



                (!string.IsNullOrEmpty(p.ExternalJobId) && p.ExternalJobId == j.Id) ||



                (!string.IsNullOrEmpty(p.JobUrl) && (p.JobUrl == j.Url || p.JobUrl.Contains(j.Id) || j.Url.Contains(p.ExternalJobId))) ||



                (p.Company.Equals(j.Company, StringComparison.OrdinalIgnoreCase) && p.JobTitle.Equals(j.Title, StringComparison.OrdinalIgnoreCase)));



        }







        bool isReactFrontendSearch = options.TargetStack == "React"
            && !string.IsNullOrWhiteSpace(options.CustomQuery)
            && !HasDotNetOrCSharp(options.CustomQuery, "");
        bool allowSeniorFromSavedLink = !string.IsNullOrWhiteSpace(options.CustomSearchUrl)
            && options.CustomSearchUrl.Contains("senior", StringComparison.OrdinalIgnoreCase);
        bool candidateHasDisability = _candidateProfile.RespostasPadrao.PossuiDeficiencia.StartsWith("S", StringComparison.OrdinalIgnoreCase);

        var filteredJobs = new List<ScrapedJob>();

        foreach (var job in candidateJobs)
        {
            if (!candidateHasDisability && IsPcdExclusive(job.Title))
            {
                AddLog($"🚫 [FILTRO ELEGIBILIDADE] Descartando: '{job.Title}' ({job.Company}) -> Vaga exclusiva PcD.");
                await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", $"Elegibilidade: Vaga exclusiva para PcD ('{job.Title}')");
                continue;
            }

            if (IsSeniorOrIntern(job.Title, allowSeniorFromSavedLink))
            {
                AddLog($"🚫 [FILTRO SENIORIDADE] Descartando: '{job.Title}' ({job.Company}) -> Nível Sênior/Lead/Estágio ignorado. Foco: Pleno/Júnior.");
                await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", $"Senioridade Incompatível: Título classificado como Sênior ou Estágio ('{job.Title}')");
                continue;
            }

            // Descarta imediatamente se o título contém stack explicitamente incompatível (Java, Python, PHP, etc.)
            bool hasAllowedStackInTitle = HasDotNetOrCSharp(job.Title, "") || (isReactFrontendSearch && HasReactOrFrontend(job.Title, ""));
            if (HasIncompatibleTechInTitle(job.Title) && !hasAllowedStackInTitle)
            {
                AddLog($"🚫 [FILTRO STACK] Descartando: '{job.Title}' ({job.Company}) -> Título com stack incompatível (Java/Python/PHP/etc).");
                await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", $"Stack Incompatível no Título: '{job.Title}'");
                continue;
            }

            // Regra Fundamental Obrigatória: Contexto da vaga DEVE mencionar .NET / C# (ou React/Front-End quando Super Filtro 4 estiver ativo) ou ser título genérico elegível para validação ao vivo
            bool hasDotNetExplicit = HasDotNetOrCSharp(job.Title, job.Desc);
            bool hasReactExplicit = isReactFrontendSearch && HasReactOrFrontend(job.Title, job.Desc);
            bool isGenericDev = IsGenericDevTitle(job.Title);

            if (!hasDotNetExplicit && !hasReactExplicit && !isGenericDev)
            {
                string expectedStackMsg = isReactFrontendSearch ? "React / Front-End ou .NET / C#" : ".NET / C#";
                AddLog($"🛡️ [FILTRO OBRIGATÓRIO STACK] Descartando: '{job.Title}' ({job.Company}) -> Sem menção a {expectedStackMsg} no cartão inicial.");
                await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", $"Filtro Obrigatório: Vaga sem menção a {expectedStackMsg}");
                continue;
            }

            if (!hasDotNetExplicit && !hasReactExplicit && isGenericDev)
            {
                AddLog($"🔍 [TRIAGEM GENÉRICA] '{job.Title}' ({job.Company}) -> Título fullstack/aberto; descrição completa será inspecionada ao vivo no LinkedIn.");
            }







            // Filtro por Escopo (Nacional / Internacional)



            var analysis = AnalyzeJob(job.Title, job.Desc, job.Company, job.Location);



            if (options.Scope == "National")



            {



                if (analysis.Language == "EN" || job.Location.Contains("Worldwide", StringComparison.OrdinalIgnoreCase) || job.Location.Contains("United States", StringComparison.OrdinalIgnoreCase))



                {



                    AddLog($"🇧🇷 [FILTRO ESCOPO] Descartando: '{job.Title}' ({job.Company}) -> Vaga em Inglês/Exterior ('{job.Location}').");



                    await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", $"Escopo Nacional: Vaga em Inglês ou exterior ('{job.Location}')");



                    continue;



                }



            }



            else if (options.Scope == "International")



            {



                if (analysis.Language == "PT")



                {



                    AddLog($"🌐 [FILTRO ESCOPO] Descartando: '{job.Title}' ({job.Company}) -> Vaga em Português ignorada pelo filtro 'Apenas Internacional'.");



                    await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", "Escopo Internacional: Vaga em Português ignorada pelo filtro Internacional");



                    continue;



                }



            }







            // Filtro por Stack (apenas se não estiver usando Super Filtro Booleano)



            if (string.IsNullOrWhiteSpace(options.CustomQuery))



            {



                if (options.TargetStack == "React" && !job.Desc.Contains("React", StringComparison.OrdinalIgnoreCase) && !job.Title.Contains("React", StringComparison.OrdinalIgnoreCase))



                {



                    AddLog($"💻 [FILTRO STACK] Descartando: '{job.Title}' ({job.Company}) -> Não menciona React.");



                    await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", "Stack Incompatível: Vaga sem menção a React");



                    continue;



                }



                if (options.TargetStack == "Angular" && !job.Desc.Contains("Angular", StringComparison.OrdinalIgnoreCase) && !job.Title.Contains("Angular", StringComparison.OrdinalIgnoreCase))



                {



                    AddLog($"💻 [FILTRO STACK] Descartando: '{job.Title}' ({job.Company}) -> Não menciona Angular.");



                    await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", "Stack Incompatível: Vaga sem menção a Angular");



                    continue;



                }



                if (options.TargetStack == "Backend" && (job.Desc.Contains("React", StringComparison.OrdinalIgnoreCase) || job.Desc.Contains("Angular", StringComparison.OrdinalIgnoreCase)))



                {



                    AddLog($"💻 [FILTRO STACK] Descartando: '{job.Title}' ({job.Company}) -> Vaga de Front-end ignorada. Foco: Back-End puro.");



                    await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", "Stack Incompatível: Foco Back-End puro");



                    continue;



                }



            }







            // Filtro de vagas já processadas no banco



            if (IsAlreadyProcessed(job))



            {



                var prev = processedApps.First(p =>



                    (!string.IsNullOrEmpty(p.ExternalJobId) && p.ExternalJobId == job.Id) ||



                    (!string.IsNullOrEmpty(p.JobUrl) && (p.JobUrl == job.Url || p.JobUrl.Contains(job.Id) || job.Url.Contains(p.ExternalJobId))) ||



                    (p.Company.Equals(job.Company, StringComparison.OrdinalIgnoreCase) && p.JobTitle.Equals(job.Title, StringComparison.OrdinalIgnoreCase)));



                AddLog($"⏭️ [VAGA JÁ NO BANCO] '{job.Title}' ({job.Company}) já está registrada com status '{prev.Status}'. Pulando para a próxima...");



                await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Já no Banco", $"Já Processada: Registrada anteriormente no banco com status '{prev.Status}'");



                continue;



            }







            AddLog($"✅ [VAGA APROVADA] '{job.Title}' ({job.Company}) -> Compatível com seu perfil ({analysis.Stack})!");



            await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Aprovada", "Vaga Compatível: Aprovada para fila de candidatura", $"Stack: {analysis.Stack} | Idioma: {analysis.Language}");



            filteredJobs.Add(job);



        }







        // Combinar vagas inéditas (fallback fixo apenas no modo Simulação para não poluir buscas reais)
        var allCandidatePool = new List<ScrapedJob>(filteredJobs);
        if (options.Mode == "Simulation")
        {
            var fallbackJobs = GetVerifiedRealJobs(options.Platform)
                .Where(j => !IsSeniorOrIntern(j.Title) && HasDotNetOrCSharp(j.Title, j.Desc) && !IsAlreadyProcessed(j) && !allCandidatePool.Any(c => c.Id == j.Id || c.Url == j.Url))
                .Where(j => {
                    if (options.Scope == "National") return AnalyzeJob(j.Title, j.Desc, j.Company, j.Location).Language != "EN";
                    if (options.Scope == "International") return AnalyzeJob(j.Title, j.Desc, j.Company, j.Location).Language == "EN";
                    return true;
                });
            allCandidatePool.AddRange(fallbackJobs);
        }







        if (!allCandidatePool.Any())



        {



            AddLog("[AVISO] Todas as vagas compatíveis já foram candidatadas ou marcadas para revisão!");



            await browser.CloseAsync();



            return;



        }







        AddLog($"[FILA DE VAGAS] {allCandidatePool.Count} vaga(s) inédita(s) na fila. Meta: {options.MaxApplications} candidatura(s) enviada(s).");







        int successfulApplications = 0;



        int evaluatedIndex = 0;







        foreach (var job in allCandidatePool)



        {



            if (successfulApplications >= options.MaxApplications)



            {



                AddLog($"🎯 [META ATINGIDA] {successfulApplications}/{options.MaxApplications} candidatura(s) enviada(s) com sucesso!");



                break;



            }







            ct.ThrowIfCancellationRequested();



            evaluatedIndex++;







            AddLog($"--------------------------------------------------");



            AddLog($"[AVALIANDO VAGA {evaluatedIndex}/{allCandidatePool.Count} | SUCESSOS: {successfulApplications}/{options.MaxApplications}] '{job.Title}'");



            AddLog($"[EMPRESA] {job.Company} | Local: {job.Location}");



            AddLog($"[LINK DIRETO] {job.Url}");







            // 1. Análise Linguística & Stack Inicial



            var initialAnalysis = AnalyzeJob(job.Title, job.Desc, job.Company, job.Location);



            string detectedStack = initialAnalysis.Stack;



            string cvFileName = initialAnalysis.CvFileName;



            string detectedLang = initialAnalysis.Language;







            if (initialAnalysis.Language == "EN")



            {



                AddLog($"🌐 [IDIOMA DA VAGA] Detectado Inglês (Score EN: {initialAnalysis.EnScore} vs PT: {initialAnalysis.PtScore}) -> Vinculando CV Internacional em Inglês: {cvFileName}");



            }



            else



            {



                AddLog($"🇧🇷 [IDIOMA DA VAGA] Detectado Português (Score PT: {initialAnalysis.PtScore} vs EN: {initialAnalysis.EnScore}) -> Vinculando CV em Português: {cvFileName}");



            }







            AddLog($"[STACK DETECTADA] {detectedStack}");



            AddLog($"[CV VINCULADO] {cvFileName}");







            // 3. CANDIDATURA REAL OU MAPEAMENTO



            string finalStatus = "Capturada";



            DateTime? appliedTime = null;







            if (!job.IsEasyApply)



            {



                finalStatus = "Externa (Site)";



                AddLog("🟣 [TRAVA EASY APPLY] Esta vaga redireciona para o site próprio da empresa.");



                AddLog("🟣 [AÇÃO] Marcada como 'Externa (Site)' para você abrir e candidatar manualmente.");



            }



            else



            {



                if (options.Mode == "Apply" && options.Platform == "LinkedIn")



                {



                    ct.ThrowIfCancellationRequested();



                    AddLog($"⚡ [CANDIDATURA REAL] Processando formulário Easy Apply diretamente na sua conta...");







                    var applyResult = await ProcessEasyApplyModalAsync(page, job, cvDir, cvFileName, detectedStack, _candidateProfile, ct, isReactFrontendSearch);







                    cvFileName = applyResult.CvFileName;



                    detectedStack = applyResult.DetectedStack;



                    detectedLang = applyResult.DetectedLanguage;







                    if (applyResult.Success)



                    {



                        finalStatus = "Candidatada";



                        appliedTime = DateTime.UtcNow;



                        successfulApplications++;



                        AddLog($"🎉 [SUCESSO TOTAL ({successfulApplications}/{options.MaxApplications})] Candidatura registrada no seu perfil do LinkedIn com o CV: {cvFileName}!");



                    }



                    else



                    {



                        if (applyResult.IsLocked)



                        {



                            finalStatus = "Trancada";



                            AddLog($"🔒 [VAGA TRANCADA] Vaga encerrada pelo recrutador no LinkedIn. Marcando como 'Trancada'.");



                        }



                        else



                        {



                            finalStatus = "Requer Revisão";



                            AddLog($"⚠️ [ATENÇÃO] Vaga não pôde ser enviada automaticamente (marcada como 'Requer Revisão'). Continuando busca até atingir a meta...");



                        }



                    }



                }



                else if (options.Mode == "Apply" && options.Platform == "Indeed")



                {



                    AddLog($"⚡ Processando formulário Indeed Apply para '{job.Title}' com motor DeepSeek e CV dinâmico...");



                    var applyResult = await ProcessIndeedApplyAsync(page, job, cvDir, cvFileName, detectedStack, _candidateProfile, ct);







                    cvFileName = applyResult.CvFileName;



                    detectedStack = applyResult.DetectedStack;



                    detectedLang = applyResult.DetectedLanguage;







                    if (applyResult.Success)



                    {



                        finalStatus = "Candidatada";



                        appliedTime = DateTime.UtcNow;



                        successfulApplications++;



                        AddLog($"🎉 [SUCESSO TOTAL ({successfulApplications}/{options.MaxApplications})] Candidatura registrada no Indeed com o CV: {cvFileName}!");



                    }



                    else



                    {



                        if (applyResult.WasDiscardedStack)



                        {



                            finalStatus = "Descartada";



                            AddLog($"🛡️ [DESCARTADA] Vaga descartada: sem requisitos de .NET/C# no anúncio.");



                        }



                        else



                        {



                            finalStatus = "Requer Revisão";



                            AddLog($"⚠️ [ATENÇÃO] Vaga Indeed não pôde ser enviada automaticamente (marcada como 'Requer Revisão'). Continuando busca até atingir a meta...");



                        }



                    }



                }



                else



                {



                    finalStatus = "Capturada";



                    AddLog("🔵 [MODO SEGURO] Vaga Easy Apply mapeada com sucesso (nenhuma submissão realizada).");



                }



            }







            string jobNotes = (finalStatus == "Trancada")



                ? $"Vaga encerrada pelo recrutador no LinkedIn (Não aceita mais candidaturas). Descrição: {job.Desc.Substring(0, Math.Min(100, job.Desc.Length))}..."



                : $"Vaga real capturada. Idioma: {detectedLang}. EasyApply: {(job.IsEasyApply ? "SIM" : "NAO (Externa)")}. Descrição: {job.Desc.Substring(0, Math.Min(100, job.Desc.Length))}...";







            // Gravar ou atualizar no SQL Server



            var existing = await db.JobApplications.FirstOrDefaultAsync(x => x.Platform == options.Platform && (x.ExternalJobId == job.Id || x.JobUrl == job.Url), ct);



            if (existing == null)



            {



                var record = new JobApplication



                {



                    Platform = options.Platform,



                    ExternalJobId = job.Id,



                    JobTitle = job.Title,



                    Company = job.Company,



                    Location = job.Location,



                    JobUrl = job.Url,



                    DetectedStack = detectedStack,



                    ResumeUsed = cvFileName,



                    Status = finalStatus,



                    IsSimulation = false,



                    Notes = jobNotes,



                    AppliedAt = appliedTime,



                    CreatedAt = DateTime.UtcNow



                };







                db.JobApplications.Add(record);



                await db.SaveChangesAsync(ct);



                AddLog($"[SQL SERVER] Salvo no banco! ID: {record.Id} | Status: {finalStatus} | CV: {cvFileName}");



            }



            else



            {



                existing.Status = finalStatus;



                existing.AppliedAt = appliedTime;



                existing.ResumeUsed = cvFileName;



                existing.DetectedStack = detectedStack;



                existing.Notes = jobNotes;



                await db.SaveChangesAsync(ct);



                AddLog($"[SQL SERVER] Registro atualizado! ID: {existing.Id} | Status: {finalStatus} | CV: {cvFileName}");



            }







            if (successfulApplications >= options.MaxApplications)



            {



                AddLog($"🎯 [META CONCLUÍDA] Atingida a meta de {successfulApplications} candidatura(s) enviada(s)!");



                break;



            }







            if (evaluatedIndex < allCandidatePool.Count)



            {



                int humanInterval = Random.Shared.Next(6000, 10000);



                AddLog($"⏳ [INTERVALO ORGÂNICO] Aguardando {humanInterval / 1000}s antes de avaliar a próxima vaga...");



                await Task.Delay(humanInterval, ct);



            }



        }







        AddLog($"🏁 Execução finalizada! Total de candidaturas enviadas: {successfulApplications}/{options.MaxApplications} (Total de vagas avaliadas: {evaluatedIndex}).");



        await Task.Delay(2000, ct);



    }



    finally



        {



            try



            {



                if (page != null)



                {



                    var video = page.Video;



                    await page.CloseAsync();



                    if (context != null) await context.CloseAsync();







                    if (video != null)



                    {



                        try



                        {



                            string videoPath = await video.PathAsync();



                            if (File.Exists(videoPath))



                            {



                                string latestWebm = Path.Combine(recordingsDir, "latest_application.webm");



                                File.Copy(videoPath, latestWebm, overwrite: true);



                                AddLog("🎥 [VÍDEO DE CAPTURA] Gravação da tela salva com sucesso em /recordings/latest_application.webm!");



                            }



                        }



                        catch { }



                    }



                }



                else if (context != null)



                {



                    await context.CloseAsync();



                }



            }



            catch (Exception ex)



            {



                AddLog($"[INFO VÍDEO] Finalização do vídeo: {ex.Message}");



            }







            try



            {



                if (browser != null)



                {



                    await browser.CloseAsync();



                }



            }



            catch { }







            CleanTemporaryRecordings(recordingsDir);



            CleanupOrphanPlaywrightProcesses();



        }



    }







    private Task ExecuteRetryWorkflowAsync(int applicationId, CancellationToken ct)



    {



        return ExecuteBatchRetryWorkflowAsync(new List<int> { applicationId }, ct);



    }







    private async Task ExecuteBatchRetryWorkflowAsync(List<int> applicationIds, CancellationToken ct)



    {



        LoadCandidateProfile();







        using var scope = _serviceProvider.CreateScope();



        var db = scope.ServiceProvider.GetRequiredService<JobHunterDbContext>();



        var apps = await db.JobApplications.Where(a => applicationIds.Contains(a.Id)).ToListAsync(ct);







        if (apps.Count == 0)



        {



            AddLog($"❌ [ERRO] Nenhuma vaga encontrada no banco de dados para os IDs informados.");



            return;



        }







        // Manter a ordem original dos IDs selecionados



        apps = apps.OrderBy(a => applicationIds.IndexOf(a.Id)).ToList();



        bool isBatch = apps.Count > 1;







        if (isBatch)



        {



            AddLog($"🚀 [DISPARO EM SEQUÊNCIA] Iniciando fila para {apps.Count} vaga(s) selecionada(s)...");



        }



        else



        {



            var single = apps[0];



            AddLog($"🚀 [INSISTIR / RETRY] Iniciando reaplicação direcionada na vaga #{single.Id}: '{single.JobTitle}' ({single.Company})");



            AddLog($"   🔗 URL: {single.JobUrl}");



        }







        string cvDir = _config["JobHunter:CvDirectory"] ?? Path.Combine(Directory.GetCurrentDirectory(), "CVs");



        int slowMo = _config.GetValue<int>("JobHunter:SlowMoMs", 60);







        ct.ThrowIfCancellationRequested();







        using var playwright = await Playwright.CreateAsync();



        string retryPlatform = apps.FirstOrDefault()?.Platform ?? "LinkedIn";



        string stateFile = retryPlatform == "Indeed" ? "indeed_state.json" : "linkedin_state.json";



        string statePath = Path.Combine(AppContext.BaseDirectory, stateFile);



        if (!File.Exists(statePath))



        {



            string localState = Path.Combine(Directory.GetCurrentDirectory(), stateFile);



            if (File.Exists(localState)) statePath = localState;



        }



        AddLog($"[PLAYWRIGHT] Inicializando Chromium para automação ({retryPlatform})...");







        string recordingsDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "recordings");



        if (!Directory.Exists(recordingsDir))



        {



            Directory.CreateDirectory(recordingsDir);



        }







        IBrowser? browser = null;



        IBrowserContext? context = null;



        IPage? page = null;







        try



        {



            bool enableVideo = _config.GetValue<bool>("JobHunter:EnableVideoRecording", false);



            browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions



            {



                Headless = false,



                SlowMo = slowMo,



                Args = new[]



                {



                    "--disable-blink-features=AutomationControlled",



                    "--start-maximized",



                    "--no-sandbox",



                    "--disable-infobars",



                    "--disable-dev-shm-usage",



                    "--disable-background-networking",



                    "--disable-default-apps",



                    "--disable-extensions",



                    "--disable-sync",



                    "--disable-translate",



                    "--renderer-process-limit=4"



                }



            });







            var contextOptions = new BrowserNewContextOptions



            {



                ViewportSize = new ViewportSize { Width = 1440, Height = 900 },



                UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",



                Locale = "pt-BR",



                TimezoneId = "America/Sao_Paulo"



            };







            if (enableVideo)



            {



                contextOptions.RecordVideoDir = recordingsDir;



                contextOptions.RecordVideoSize = new() { Width = 1280, Height = 720 };



            }







            if (File.Exists(statePath))



            {



                contextOptions.StorageStatePath = statePath;



                AddLog($"[SESSÃO] Carregando cookies e sessão salvos em {stateFile}...");



            }







            context = await browser.NewContextAsync(contextOptions);







            await context.AddInitScriptAsync(@"() => {



                Object.defineProperty(navigator, 'webdriver', {



                    get: () => undefined



                });



                window.chrome = {



                    app: { isInstalled: false },



                    webstore: { onInstallStageChanged: {}, onDownloadProgress: {} },



                    runtime: {



                        PlatformOs: { MAC: 'mac', WIN: 'win', ANDROID: 'android', CROS: 'cros', LINUX: 'linux', OPENBSD: 'openbsd' },



                        PlatformArch: { ARM: 'arm', X86_32: 'x86-32', X86_64: 'x86-64' },



                        PlatformNaclArch: { ARM: 'arm', X86_32: 'x86-32', X86_64: 'x86-64' },



                        OnInstalledReason: { INSTALL: 'install', UPDATE: 'update', CHROME_UPDATE: 'chrome_update', SHARED_MODULE_UPDATE: 'shared_module_update' },



                        OnRestartRequiredReason: { APP_UPDATE: 'app_update', OS_UPDATE: 'os_update', PERIODIC: 'periodic' }



                    }



                };



                Object.defineProperty(navigator, 'plugins', {



                    get: () => [



                        { name: 'PDF Viewer', filename: 'internal-pdf-viewer', description: 'Portable Document Format' },



                        { name: 'Chrome PDF Viewer', filename: 'internal-pdf-viewer', description: 'Portable Document Format' },



                        { name: 'Chromium PDF Viewer', filename: 'internal-pdf-viewer', description: 'Portable Document Format' }



                    ]



                });



                Object.defineProperty(navigator, 'languages', {



                    get: () => ['pt-BR', 'pt', 'en-US', 'en']



                });



                if (window.navigator.permissions) {



                    const originalQuery = window.navigator.permissions.query;



                    window.navigator.permissions.query = (parameters) => (



                        parameters && parameters.name === 'notifications' ?



                            Promise.resolve({ state: Notification.permission }) :



                            originalQuery(parameters)



                    );



                }



            }");







            page = await context.NewPageAsync();







            if (retryPlatform == "Indeed")



            {



                AddLog("🔍 [AUTENTICAÇÃO] Verificando sessão do Indeed...");



                try



                {



                    await page.GotoAsync("https://br.indeed.com", new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 25000 });



                }



                catch (Exception ex)



                {



                    AddLog($"[AVISO REDE INDEED] {ex.Message}");



                }







                bool isLoggedIn = false;



                try



                {



                    var accountEl = await page.WaitForSelectorAsync("button#account-menu-button, button[data-testid='account-menu'], a[href*='/account'], a[href*='/profile'], [data-testid='user-avatar']", new() { Timeout = 4000 });



                    isLoggedIn = (accountEl != null);



                }



                catch { }







                if (!isLoggedIn)



                {



                    try



                    {



                        bool noSignInBtn = await page.EvaluateAsync<bool>(@"() => {



                            return !document.querySelector('a[data-gnav-element-name=""sign-in""], a[href*=""secure.indeed.com/auth""], a[href*=""secure.indeed.com/account/login""]');



                        }");



                        if (noSignInBtn && page.Url.Contains("indeed.com") && !page.Url.Contains("/auth") && !page.Url.Contains("/login"))



                        {



                            isLoggedIn = true;



                        }



                    }



                    catch { }



                }







                if (!isLoggedIn)



                {



                    AddLog("⚠️ [LOGIN NECESSÁRIO] Sessão do Indeed não detectada na janela do Chromium.");



                    AddLog("👉 Efetue o login no Indeed se necessário. Aguardando até 2 minutos...");



                    var waitStart = DateTime.UtcNow;



                    while (!isLoggedIn && (DateTime.UtcNow - waitStart).TotalMinutes < 2)



                    {



                        ct.ThrowIfCancellationRequested();



                        try



                        {



                            if (!page.Url.Contains("/auth") && !page.Url.Contains("/login") && !page.Url.Contains("account/login"))



                            {



                                var acc = await page.WaitForSelectorAsync("button#account-menu-button, button[data-testid='account-menu'], a[href*='/account'], a[href*='/profile'], [data-testid='user-avatar']", new() { Timeout = 2500 });



                                if (acc != null) { isLoggedIn = true; break; }



                            }



                        }



                        catch { }



                        await Task.Delay(2000, ct);



                    }







                    if (isLoggedIn)



                    {



                        try



                        {



                            await context.StorageStateAsync(new BrowserContextStorageStateOptions { Path = statePath });



                            AddLog("💾 [SESSÃO SALVA] Sessão do Indeed atualizada e salva com sucesso!");



                        }



                        catch { }



                    }



                }



                else



                {



                    AddLog("✅ [SESSÃO ATIVA] Você já está autenticado no Indeed!");



                }



            }



            else



            {



                AddLog("🔍 [AUTENTICAÇÃO] Verificando sessão do LinkedIn...");



                try



                {



                    await page.GotoAsync("https://www.linkedin.com/feed/", new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 25000 });



                }



                catch (Exception ex)



                {



                    AddLog($"[AVISO REDE] {ex.Message}");



                }







                bool isLoggedIn = page.Url.Contains("/feed") || page.Url.Contains("/jobs") || page.Url.Contains("/in/");



                if (!isLoggedIn)



                {



                    try



                    {



                        var navElement = await page.WaitForSelectorAsync(".global-nav__me, nav.global-nav, #global-nav-search, .feed-identity-module", new() { Timeout = 4000 });



                        isLoggedIn = (navElement != null);



                    }



                    catch { }



                }







                if (!isLoggedIn)



                {



                    AddLog("⚠️ [LOGIN NECESSÁRIO] Sessão não detectada na janela do Chromium.");



                    AddLog("👉 Efetue o login no LinkedIn se necessário. Aguardando até 2 minutos...");



                    var waitStart = DateTime.UtcNow;



                    while (!isLoggedIn && (DateTime.UtcNow - waitStart).TotalMinutes < 2)



                    {



                        ct.ThrowIfCancellationRequested();



                        if (page.Url.Contains("/feed") || page.Url.Contains("/jobs") || page.Url.Contains("/in/"))



                        {



                            isLoggedIn = true;



                            break;



                        }



                        try



                        {



                            var navElement = await page.WaitForSelectorAsync(".global-nav__me, nav.global-nav", new() { Timeout = 2000 });



                            if (navElement != null) { isLoggedIn = true; break; }



                        }



                        catch { }



                        await Task.Delay(2000, ct);



                    }







                    if (isLoggedIn)



                    {



                        try



                        {



                            await context.StorageStateAsync(new BrowserContextStorageStateOptions { Path = statePath });



                            AddLog("💾 [SESSÃO SALVA] Sessão atualizada e salva com sucesso!");



                        }



                        catch { }



                    }



                }



                else



                {



                    AddLog("✅ [SESSÃO ATIVA] Você já está autenticado no LinkedIn!");



                }



            }







            int currentIdx = 0;



            int total = apps.Count;



            int successCount = 0;







            foreach (var app in apps)



            {



                currentIdx++;



                ct.ThrowIfCancellationRequested();







                string logPrefix = isBatch ? $"[FILA ({currentIdx}/{total})]" : "[RETRY]";



                if (isBatch)



                {



                    AddLog($"\n━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━");



                    AddLog($"🎯 {logPrefix} Processando Vaga #{app.Id}: '{app.JobTitle}' ({app.Company})");



                    AddLog($"   🔗 URL: {app.JobUrl}");



                }







                try



                {



                    var scrapedJob = new ScrapedJob(



                        string.IsNullOrEmpty(app.ExternalJobId) ? app.Id.ToString() : app.ExternalJobId,



                        app.JobTitle,



                        app.Company,



                        app.Location ?? "Remoto",



                        app.JobUrl,



                        app.Notes ?? "",



                        true



                    );







                    string initialCv = string.IsNullOrWhiteSpace(app.ResumeUsed) ? "Bruno_Nascimento_CV_NET_Backend.docx" : app.ResumeUsed;



                    string initialStack = string.IsNullOrWhiteSpace(app.DetectedStack) ? "DotNet_Backend" : app.DetectedStack;







                    EasyApplyResult applyResult;



                    if (app.Platform == "Indeed")



                    {



                        AddLog($"⚡ {logPrefix} Processando formulário Indeed Apply com o motor DeepSeek e seletor infalível de CV...");



                        applyResult = await ProcessIndeedApplyAsync(page, scrapedJob, cvDir, initialCv, initialStack, _candidateProfile, ct);



                    }



                    else



                    {



                        AddLog($"⚡ {logPrefix} Processando formulário Easy Apply com o motor DeepSeek e seletor infalível de CV...");



                        applyResult = await ProcessEasyApplyModalAsync(page, scrapedJob, cvDir, initialCv, initialStack, _candidateProfile, ct);



                    }







                    if (applyResult.Success)



                    {



                        app.Status = "Candidatada";



                        app.AppliedAt = DateTime.UtcNow;



                        app.ResumeUsed = applyResult.CvFileName;



                        app.DetectedStack = applyResult.DetectedStack;



                        app.ErrorMessage = null;



                        app.Notes = isBatch



                            ? $"Candidatura enviada via disparo em lote ({currentIdx}/{total}) com o CV: {applyResult.CvFileName} às {DateTime.Now:dd/MM/yyyy HH:mm:ss}"



                            : $"Candidatura enviada via 'Insistir Novamente' com o CV: {applyResult.CvFileName} às {DateTime.Now:dd/MM/yyyy HH:mm:ss}";



                        await db.SaveChangesAsync(ct);



                        successCount++;



                        AddLog($"🎉 {logPrefix} [SUCESSO] Candidatura registrada no seu perfil com o CV: {applyResult.CvFileName}!");



                        await RecordAuditAsync(app.JobTitle, app.Company, app.Location ?? "Remoto", app.JobUrl, isBatch ? "Candidatada (Lote)" : "Candidatada (Retry)", $"Reaplicação realizada com sucesso usando {applyResult.CvFileName}");



                    }



                    else



                    {



                        if (applyResult.IsLocked)



                        {



                            app.Status = "Trancada";



                            app.Notes = "Vaga encerrada pelo recrutador no LinkedIn (Não aceita mais candidaturas).";



                            app.ErrorMessage = "Vaga trancada/encerrada no LinkedIn.";



                            AddLog($"🔒 {logPrefix} [TRANCADA] Vaga encerrada pelo recrutador no LinkedIn. Status atualizado para 'Trancada'.");



                            await RecordAuditAsync(app.JobTitle, app.Company, app.Location ?? "Remoto", app.JobUrl, "Trancada", "Vaga encerrada pelo recrutador no LinkedIn.");



                        }



                        else if (applyResult.WasDiscardedStack)



                        {



                            app.Status = "Descartada";



                            app.Notes = "Vaga descartada: anúncio oficial sem requisitos de .NET / C#.";



                            app.ErrorMessage = "Vaga incompatível com a stack (.NET/C# ausente).";



                            AddLog($"🛡️ {logPrefix} [DESCARTADA] Vaga sem menção a .NET / C#. Atualizada para 'Descartada'.");



                            await RecordAuditAsync(app.JobTitle, app.Company, app.Location ?? "Remoto", app.JobUrl, isBatch ? "Descartada (Lote)" : "Descartada (Retry)", "Descrição sem requisitos de .NET / C#.");



                        }



                        else



                        {



                            app.Status = "Requer Revisão";



                            AddLog($"⚠️ {logPrefix} [CONCLUÍDO] Candidatura não finalizada de forma autônoma. Mantida em 'Requer Revisão' para segurança.");



                            await RecordAuditAsync(app.JobTitle, app.Company, app.Location ?? "Remoto", app.JobUrl, isBatch ? "Requer Revisão (Lote)" : "Requer Revisão (Retry)", $"Reaplicação finalizada. CV validado: {applyResult.CvFileName}");



                        }



                        app.ResumeUsed = applyResult.CvFileName;



                        app.DetectedStack = applyResult.DetectedStack;



                        await db.SaveChangesAsync(ct);



                    }



                }



                catch (OperationCanceledException)



                {



                    throw;



                }



                catch (Exception ex)



                {



                    AddLog($"❌ {logPrefix} [ERRO] Falha ao processar vaga #{app.Id}: {ex.Message}");



                    app.ErrorMessage = ex.Message;



                    await db.SaveChangesAsync(CancellationToken.None);



                }







                if (isBatch && currentIdx < total)



                {



                    AddLog($"⏳ Aguardando 3 segundos antes da próxima vaga da fila ({currentIdx + 1}/{total})...");



                    await Task.Delay(3000, ct);



                }



            }







            if (isBatch)



            {



                AddLog($"\n🏁 ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━");



                AddLog($"🎉 [DISPARO EM SEQUÊNCIA CONCLUÍDO] Fila finalizada com sucesso! {successCount} de {total} vagas candidatadas.");



            }



        }



        catch (OperationCanceledException)



        {



            throw;



        }



        catch (Exception ex)



        {



            AddLog($"❌ [ERRO RETRY/LOTE] {ex.Message}");



        }



        finally



        {



            try



            {



                if (page != null)



                {



                    var video = page.Video;



                    await page.CloseAsync();



                    if (context != null) await context.CloseAsync();







                    if (video != null)



                    {



                        try



                        {



                            string videoPath = await video.PathAsync();



                            if (File.Exists(videoPath))



                            {



                                string latestWebm = Path.Combine(recordingsDir, "latest_application.webm");



                                File.Copy(videoPath, latestWebm, overwrite: true);



                                AddLog("🎥 [VÍDEO DE CAPTURA] Gravação salva com sucesso!");



                            }



                        }



                        catch { }



                    }



                }



                else if (context != null)



                {



                    await context.CloseAsync();



                }



            }



            catch (Exception ex)



            {



                AddLog($"[INFO VÍDEO] Finalização do vídeo: {ex.Message}");



            }







            try



            {



                if (browser != null)



                {



                    await browser.CloseAsync();



                }



            }



            catch { }







            CleanTemporaryRecordings(recordingsDir);



            CleanupOrphanPlaywrightProcesses();



        }



    }







    [System.Runtime.InteropServices.DllImport("user32.dll")]



    private static extern bool SetForegroundWindow(IntPtr hWnd);







    [System.Runtime.InteropServices.DllImport("user32.dll")]



    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);







    private static void FocusBrowserWindow()



    {



        try



        {



            var chromeProcesses = System.Diagnostics.Process.GetProcessesByName("chrome")



                .Concat(System.Diagnostics.Process.GetProcessesByName("chromium"));







            foreach (var proc in chromeProcesses)



            {



                try



                {



                    string? path = null;



                    try { path = proc.MainModule?.FileName; } catch { }



                    if (path != null && path.Contains("ms-playwright", StringComparison.OrdinalIgnoreCase))



                    {



                        if (proc.MainWindowHandle != IntPtr.Zero)



                        {



                            ShowWindow(proc.MainWindowHandle, 9); // SW_RESTORE



                            ShowWindow(proc.MainWindowHandle, 3); // SW_MAXIMIZE



                            SetForegroundWindow(proc.MainWindowHandle);



                        }



                    }



                }



                catch { }



            }



        }



        catch { }



    }







    public static void CleanupOrphanPlaywrightProcesses()



    {



        try



        {



            var targets = System.Diagnostics.Process.GetProcessesByName("chrome")



                .Concat(System.Diagnostics.Process.GetProcessesByName("chromium"))



                .Concat(System.Diagnostics.Process.GetProcessesByName("ffmpeg-win64"))



                .Concat(System.Diagnostics.Process.GetProcessesByName("node"));







            foreach (var proc in targets)



            {



                try



                {



                    string? path = null;



                    try { path = proc.MainModule?.FileName; } catch { }



                    if (path != null && path.Contains("ms-playwright", StringComparison.OrdinalIgnoreCase))



                    {



                        if (!proc.HasExited)



                        {



                            proc.Kill(entireProcessTree: true);



                        }



                    }



                }



                catch { }



            }



        }



        catch { }



    }







    private static void CleanTemporaryRecordings(string recordingsDir)



    {



        try



        {



            if (!Directory.Exists(recordingsDir)) return;



            var dirInfo = new DirectoryInfo(recordingsDir);



            foreach (var file in dirInfo.GetFiles("*.webm"))



            {



                if (!string.Equals(file.Name, "latest_application.webm", StringComparison.OrdinalIgnoreCase))



                {



                    try { file.Delete(); } catch { }



                }



            }



        }



        catch { }



    }







    private async Task<ILocator> EnsureAndGetEasyApplyModalAsync(IPage page)



    {



        try



        {



            await page.EvaluateAsync(@"() => {



                const candidates = Array.from(document.querySelectorAll('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal, [data-test-modal-id=""easy-apply-modal""], div.artdeco-modal'))



                    .filter(d => !d.closest('#msg-overlay, .msg-overlay-list-bubble') && (!d.id || !d.id.includes('msg-overlay')) && (d.offsetWidth > 0 || d.offsetHeight > 0));



                let modal = null;



                for (const c of candidates) {



                    if (c.querySelector('.jobs-easy-apply-content, form, .artdeco-modal__actionbar, footer, .jobs-document-upload, [aria-label*=""candidatura"" i], [aria-label*=""apply"" i]')) {



                        modal = c;



                        break;



                    }



                    const txt = (c.innerText || '').toLowerCase();



                    if (txt.includes('candidate-se') || txt.includes('apply') || txt.includes('revise sua candidatura') || txt.includes('perguntas')) {



                        modal = c;



                        break;



                    }



                }



                if (!modal && candidates.length > 0) modal = candidates[0];



                if (modal) {



                    document.querySelectorAll('[data-easy-apply-active-modal]').forEach(m => m.removeAttribute('data-easy-apply-active-modal'));



                    modal.setAttribute('data-easy-apply-active-modal', 'true');



                }



            }");



        }



        catch { }







        var outletModal = page.Locator("#artdeco-modal-outlet [role='dialog']:visible, #artdeco-modal-outlet .artdeco-modal:visible").First;



        if (await outletModal.CountAsync() > 0)



        {



            return outletModal;



        }







        var tagged = page.Locator("[data-easy-apply-active-modal='true']:visible").First;



        if (await tagged.CountAsync() > 0)



        {



            return tagged;



        }







        return page.Locator(".jobs-easy-apply-modal:visible, [data-test-modal-id='easy-apply-modal']:visible, div.artdeco-modal:visible").First;



    }







    private ILocator GetEasyApplyModal(IPage page)



    {



        var outletModal = page.Locator("#artdeco-modal-outlet [role='dialog']:visible, #artdeco-modal-outlet .artdeco-modal:visible");



        var tagged = page.Locator("[data-easy-apply-active-modal='true']:visible");



        var direct = page.Locator(".jobs-easy-apply-modal:visible, [data-test-modal-id='easy-apply-modal']:visible, div.artdeco-modal:visible");



        return outletModal.Or(tagged).Or(direct).First;



    }







    private static async Task<string> GetModalFingerprintAsync(IPage page)



    {



        try



        {



            return await page.EvaluateAsync<string>(@"() => {



                try {



                    const getModal = () => {



                        const candidates = Array.from(document.querySelectorAll('.jobs-easy-apply-modal, [data-test-modal-id=""easy-apply-modal""], [role=""dialog""], .artdeco-modal'))



                            .filter(d => !d.closest('#msg-overlay, .msg-overlay-list-bubble') && (!d.id || !d.id.includes('msg-overlay')));



                        for (const c of candidates) {



                            if (c.querySelector('.jobs-easy-apply-content, form, .artdeco-modal__actionbar, footer, .jobs-document-upload')) return c;



                            const txt = (c.innerText || '').toLowerCase();



                            if (txt.includes('candidate-se') || txt.includes('apply')) return c;



                        }



                        return candidates[0] || document.body;



                    };



                    const modal = getModal();



                    if (!modal) return '';



                    



                    // 1. Contador de páginas (ex: '1 de 4', '2 of 4', etc)



                    const fullText = (modal.innerText || '').replace(/\s+/g, ' ').trim();



                    const match = fullText.match(/\b(\d+)\s*(?:de|\/|of)\s*(\d+)\b/i);



                    const stepNum = match ? match[0] : '';







                    // 2. Seção atual (título da etapa: 'Contact info', 'Resume', etc)



                    const sectionHeading = modal.querySelector('h3, .jobs-easy-apply-form-section__title, legend, .artdeco-modal__header h2, h2');



                    const sectionTitle = sectionHeading ? (sectionHeading.innerText || '').trim() : '';







                    // 3. Amostra do conteúdo do formulário (primeiros 150 caracteres)



                    const contentElem = modal.querySelector('.jobs-easy-apply-modal__content, .artdeco-modal__content, form') || modal;



                    const contentSample = (contentElem.innerText || '').replace(/\s+/g, ' ').trim().substring(0, 150);







                    return (stepNum + ' | ' + sectionTitle + ' | ' + contentSample).trim();



                } catch(e) {



                    return 'error:' + e.message;



                }



            }");



        }



        catch (Exception ex)



        {



            return "cs_error:" + ex.Message;



        }



    }







    private async Task<EasyApplyResult> ProcessEasyApplyModalAsync(



        IPage page, 



        ScrapedJob job, 



        string cvDir, 



        string initialCvFileName, 



        string initialStack, 



        CandidateProfile profile, 



        CancellationToken ct,
        bool allowReactOnly = false)



    {



        ct.ThrowIfCancellationRequested();



        AddLog($"🌐 [NAVEGANDO] Acessando vaga: {job.Url}");



        



        try



        {



            await page.GotoAsync(job.Url, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 25000 });



        }



        catch (Exception ex)



        {



            AddLog($"[AVISO NAVEGAÇÃO] {ex.Message}");



        }







        FocusBrowserWindow();



        await Task.Delay(2500, ct);







        // EXTRAÇÃO DA DESCRIÇÃO COMPLETA EM TEMPO REAL DA PÁGINA DA VAGA



        string liveDescription = "";



        try



        {



            try



            {



                await page.WaitForSelectorAsync("#job-details, .jobs-description__content, .jobs-box__html-content, article.jobs-description__container, .jobs-description, section.core-section-container", new() { Timeout = 7000 });



            }



            catch { }







            // Tentar expandir o botão "See more" / "Exibir mais" / "Show more" se presente



            try



            {



                var showMoreBtn = page.Locator("button:has-text('See more'), button:has-text('Show more'), button:has-text('Exibir mais'), button[aria-label*='See more' i], button[aria-label*='Show more' i], button[aria-label*='Exibir mais' i], .jobs-description__footer-button, button.show-more-less-html__button--more, button.jobs-box__more-button").First;



                if (await showMoreBtn.CountAsync() > 0 && await showMoreBtn.IsVisibleAsync())



                {



                    await showMoreBtn.ClickAsync(new() { Timeout = 1500 });



                    await Task.Delay(500, ct);



                }



            }



            catch { }







            // 1. Extração direta via JavaScript nos containers oficiais de descrição do LinkedIn



            string extractedDom = await page.EvaluateAsync<string>(@"() => {



                // Tentar clicar em qualquer botão de expandir



                const buttons = Array.from(document.querySelectorAll('button'));



                for (const b of buttons) {



                    const txt = (b.innerText || b.getAttribute('aria-label') || '').toLowerCase().trim();



                    if (txt === 'see more' || txt === 'show more' || txt === 'exibir mais' || txt.includes('see more') || txt.includes('exibir mais')) {



                        try { b.click(); } catch(e){}



                    }



                }







                // Containers oficiais do LinkedIn estritos para descrição (sem widgets laterais)



                const selectors = [



                    '#job-details',



                    '.jobs-description__content',



                    '.jobs-box__html-content',



                    '.jobs-description-content__text',



                    '.show-more-less-html__markup',



                    'article.jobs-description__container',



                    '.jobs-description'



                ];



                for (const s of selectors) {



                    const el = document.querySelector(s);



                    if (el && el.innerText && el.innerText.trim().length > 50) {



                        const clone = el.cloneNode(true);



                        const trash = clone.querySelectorAll('.jobs-similar-jobs, .similar-jobs, [aria-label*=""semelhante"" i], [aria-label*=""similar"" i], aside, footer');



                        trash.forEach(t => t.remove());



                        const cleanDesc = clone.innerText ? clone.innerText.trim() : '';



                        if (cleanDesc.length > 50) return cleanDesc;



                    }



                }







                // Procurar pela seção 'Sobre a vaga' ou 'About the job'



                const allHeadings = Array.from(document.querySelectorAll('h2, h3, h4, span, div')).filter(el => {



                    const t = (el.innerText || '').toLowerCase().trim();



                    return t === 'sobre a vaga' || t === 'about the job' || t.startsWith('sobre a vaga') || t.startsWith('about the job');



                });



                for (const h of allHeadings) {



                    const parent = h.closest('article, .jobs-box, div[class*=""description""]') || h.parentElement;



                    if (parent && parent.innerText && parent.innerText.trim().length > 60) {



                        const clone = parent.cloneNode(true);



                        const trash = clone.querySelectorAll('.jobs-similar-jobs, .similar-jobs, [aria-label*=""semelhante"" i], [aria-label*=""similar"" i], aside, footer');



                        trash.forEach(t => t.remove());



                        const cleanDesc = clone.innerText ? clone.innerText.trim() : '';



                        if (cleanDesc.length > 50) return cleanDesc;



                    }



                }







                const metaOg = document.querySelector('meta[property=""og:description""], meta[name=""description""]');



                const metaText = (metaOg && metaOg.content) ? metaOg.content.trim() : '';



                if (metaText.length > 30) return metaText;



                return '';



            }");







            if (!string.IsNullOrWhiteSpace(extractedDom) && extractedDom.Length > 50)



            {



                liveDescription = extractedDom;



                AddLog($"📖 [DESCRIÇÃO COMPLETA] Extraídos {liveDescription.Length} caracteres diretamente do container do anúncio.");



            }



            else



            {



                // 2. Tentar via Locators do Playwright



                var descElem = page.Locator("#job-details, .jobs-description__content, .jobs-box__html-content, .show-more-less-html__markup, .jobs-description").First;



                if (await descElem.CountAsync() > 0)



                {



                    string locatorText = (await descElem.InnerTextAsync()).Trim();



                    if (!string.IsNullOrWhiteSpace(locatorText) && locatorText.Length > 50)



                    {



                        liveDescription = locatorText;



                        AddLog($"📖 [DESCRIÇÃO COMPLETA] Extraídos {liveDescription.Length} caracteres via Playwright Locator.");



                    }



                }



            }



        }



        catch (Exception ex)



        {



            AddLog($"[AVISO EXTRAÇÃO DESCRIÇÃO] {ex.Message}");



        }







        // 3. Fallback infalível: Se a descrição específica ainda estiver vazia ou curta, isolar do texto do corpo da página



        if (string.IsNullOrWhiteSpace(liveDescription) || liveDescription.Length < 60)



        {



            string rawPageText = "";



            try { rawPageText = await page.InnerTextAsync("body"); } catch { }



            if (!string.IsNullOrWhiteSpace(rawPageText) && rawPageText.Length > 100)



            {



                string cleanBody = rawPageText;



                // Isolar conteúdo a partir de "Sobre a vaga" ou "About the job" para descartar cabeçalhos da UI



                int startIdx = cleanBody.IndexOf("sobre a vaga", StringComparison.OrdinalIgnoreCase);



                if (startIdx == -1) startIdx = cleanBody.IndexOf("about the job", StringComparison.OrdinalIgnoreCase);



                if (startIdx != -1)



                {



                    cleanBody = cleanBody.Substring(startIdx);



                    int endIdx = cleanBody.IndexOf("sobre a empresa", StringComparison.OrdinalIgnoreCase);



                    if (endIdx == -1) endIdx = cleanBody.IndexOf("about the company", StringComparison.OrdinalIgnoreCase);



                    if (endIdx > 60) cleanBody = cleanBody.Substring(0, endIdx);



                }







                liveDescription = cleanBody.Trim();



                AddLog($"📖 [DESCRIÇÃO COMPLETA (ISOLADA DO CORPO)] Extraídos {liveDescription.Length} caracteres sem cabeçalho da UI.");



            }



            else



            {



                liveDescription = job.Desc ?? "";



            }



        }







        // Análise linguística em tempo real com todo o texto do anúncio oficial



        var liveAnalysis = AnalyzeJob(job.Title, liveDescription, job.Company, job.Location);



        string cvFileName = liveAnalysis.CvFileName;



        string cvFullPath = Path.Combine(cvDir, cvFileName);



        string detectedStack = liveAnalysis.Stack;



        string detectedLanguage = liveAnalysis.Language;







        bool matchesLiveStack = HasDotNetOrCSharp(job.Title, liveDescription) || (allowReactOnly && HasReactOrFrontend(job.Title, liveDescription));
        if (!matchesLiveStack)
        {
            string reqStack = allowReactOnly ? ".NET / C# ou React / Front-End" : ".NET / C#";
            AddLog($"🛡️ [FILTRO OBRIGATÓRIO STACK] Descartando vaga ao vivo: '{job.Title}' ({job.Company}) -> Nenhuma menção a {reqStack} na descrição completa.");
            await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Descartada", $"Filtro Obrigatório: Descrição completa sem menção a {reqStack}");
            return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore, WasDiscardedStack: true);
        }







        // Se o arquivo por algum motivo não existir, fallback seguro



        if (!File.Exists(cvFullPath))



        {



            string fallbackCv = cvFileName.Replace("_EN.docx", ".docx");



            string fallbackPath = Path.Combine(cvDir, fallbackCv);



            if (File.Exists(fallbackPath))



            {



                AddLog($"⚠️ [FALLBACK CV] Arquivo '{cvFileName}' não encontrado. Usando: {fallbackCv}");



                cvFileName = fallbackCv;



                cvFullPath = fallbackPath;



            }



        }







        if (detectedLanguage == "EN")



        {



            AddLog($"🌐 [REFINAMENTO AO VIVO] Vaga confirmada em Inglês (Score EN: {liveAnalysis.EnScore} vs PT: {liveAnalysis.PtScore})");



            AddLog($"📄 [CURRÍCULO SELECIONADO] Vinculando versão internacional: {cvFileName}");



        }



        else



        {



            AddLog($"🇧🇷 [REFINAMENTO AO VIVO] Vaga confirmada em Português (Score PT: {liveAnalysis.PtScore} vs EN: {liveAnalysis.EnScore})");



            AddLog($"📄 [CURRÍCULO SELECIONADO] Vinculando versão nacional: {cvFileName}");



        }







        // 2. Localizar botão Easy Apply (com tolerância de espera de 5s para renderização SPA)



        var applyButton = page.Locator("button.jobs-apply-button, button:has-text('Candidatura simplificada'), button:has-text('Easy Apply'), div.jobs-apply-button--top-card button").First;



        bool isBtnVisible = false;



        try



        {



            await applyButton.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 5000 });



            isBtnVisible = true;



        }



        catch 



        {



            isBtnVisible = await applyButton.IsVisibleAsync();



        }







        if (!isBtnVisible)



        {



            // Checagem complementar de vaga fechada ou já candidatada caso o botão não esteja visível



            try



            {



                var appliedBadge = page.Locator(".jobs-applied-headline, .jobs-s-apply__status, .artdeco-inline-feedback:has-text('Candidatou-se'), .artdeco-inline-feedback:has-text('Applied')").First;



                bool isAlreadyApplied = false;



                try { isAlreadyApplied = await appliedBadge.IsVisibleAsync(); } catch { }







                var topCardText = (await page.Locator(".jobs-unified-top-card, .jobs-details__main-content, .job-view-layout, body").First.InnerTextAsync()).ToLowerInvariant();







                if (isAlreadyApplied || topCardText.Contains("candidatou-se há") || topCardText.Contains("applied ") || topCardText.Contains("sua candidatura foi enviada"))



                {



                    AddLog("ℹ️ [JÁ CANDIDATADA] Card oficial do LinkedIn confirma que você já se candidatou a esta vaga anteriormente.");



                    await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Já Candidatada", "Card oficial do LinkedIn confirma candidatura prévia.");



                    return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



                }







                if (topCardText.Contains("não aceita mais") || 



                    topCardText.Contains("no longer accepting") || 



                    topCardText.Contains("encerrada") || 



                    topCardText.Contains("closed") ||



                    topCardText.Contains("foi removido") ||



                    topCardText.Contains("foi removida") ||



                    topCardText.Contains("was removed") ||



                    topCardText.Contains("código da vaga fornecido pode ser inválido") ||



                    topCardText.Contains("não foi possível carregar a página") ||



                    topCardText.Contains("no longer available"))



                {



                    AddLog("🔒 [VAGA TRANCADA] LinkedIn confirma encerramento ou remoção do anúncio. Marcando como 'Trancada'.");



                    await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Trancada", "Vaga removida ou encerrada pelo recrutador no LinkedIn.");



                    return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore, IsLocked: true, LockReason: "Vaga removida ou encerrada pelo recrutador no LinkedIn (Não aceita mais candidaturas).");



                }



            }



            catch { }







            AddLog("⚠️ Botão de Candidatura Simplificada não está visível nesta página.");



            try



            {



                await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "no_apply_btn_debug.png") });



                using var diagScope = _serviceProvider.CreateScope();



                var diagDb = diagScope.ServiceProvider.GetRequiredService<JobHunterDbContext>();



                diagDb.JobDiagnostics.Add(new JobDiagnostic



                {



                    JobTitle = job.Title,



                    Company = job.Company,



                    StepNumber = 0,



                    IssueDetected = "Botão 'Candidatura Simplificada' ausente ou vaga externa (Gupy/Greenhouse)",



                    AiDiagnosis = "Página sem formulário nativo Easy Apply.",



                    AiActionsExecuted = null,



                    Resolved = false,



                    CreatedAt = DateTime.UtcNow



                });



                await diagDb.SaveChangesAsync(ct);



            }



            catch { }



            return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



        }







        AddLog("🖱️ Clicando no botão 'Candidatura simplificada'...");



        await applyButton.ClickAsync();



        await Task.Delay(3000, ct);







        // Tirar screenshot imediato pós-clique no Easy Apply



        try



        {



            await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "modal_debug.png") });



            AddLog("[SCREENSHOT] Captura pós-clique salva em /modal_debug.png");



        }



        catch { }







        // Checar se abriu em nova aba/janela



        if (page.Context.Pages.Count > 1)



        {



            page = page.Context.Pages[page.Context.Pages.Count - 1];



            await page.BringToFrontAsync();



            AddLog("🪟 Candidatura aberta em nova aba do navegador!");



        }







        // 3. Localizar o modal ativo da candidatura simplificada



        bool modalDetected = false;



        for (int attempt = 0; attempt < 8; attempt++)



        {



            var closeBtns = await page.Locator("button[aria-label*='Fechar']:visible, button[aria-label*='Dismiss']:visible").CountAsync();



            var headers = await page.Locator("h2:has-text('Candidate-se'), h2:has-text('Apply'), h3:has-text('Candidate-se'), h1:has-text('Candidate-se')").CountAsync();



            var contentOrForm = await page.Locator(".jobs-easy-apply-content, .jobs-easy-apply-modal, form.jobs-easy-apply-form, div[role='dialog'], div.artdeco-modal").CountAsync();







            if (closeBtns > 0 || headers > 0 || contentOrForm > 0)



            {



                modalDetected = true;



                break;



            }







            await Task.Delay(800, ct);



        }







        if (!modalDetected)



        {



            AddLog($"❌ Modal de candidatura não detectado após cliques. URL atual: {page.Url}");



            return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



        }







        AddLog("📋 Modal de Candidatura Simplificada detectado com sucesso!");







        // 4. Loop de até 8 etapas no formulário



        for (int step = 1; step <= 8; step++)



        {



            ct.ThrowIfCancellationRequested();







            // Checagem de segurança: se o navegador desviou para fora da área de vagas (ex: LinkedIn Learning, Feed, etc.)



            if (!page.Url.Contains("/jobs/"))



            {



                AddLog($"🚨 [DESVIO DETECTADO] URL atual não é de vaga ('{page.Url}'). Retornando à vaga original...");



                try



                {



                    await page.GotoAsync(job.Url, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 25000 });



                    await Task.Delay(2500, ct);



                }



                catch { }



                break;



            }







            AddLog($"📋 [ETAPA {step}] Processando dados do formulário...");







            var activeModal = await EnsureAndGetEasyApplyModalAsync(page);







            // Diagnóstico visual da etapa



            try



            {



                await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", $"step_{step}_debug.png") });



            }



            catch { }







            // Garantir visão a partir do topo do formulário



            try



            {



                await page.EvaluateAsync(@"() => {



                    const modal = document.querySelector('[data-easy-apply-active-modal=""true""]') || document.querySelector('div.artdeco-modal, .jobs-easy-apply-modal');



                    if (modal) {



                        const scroller = modal.querySelector('.jobs-easy-apply-modal__content, .artdeco-modal__content, div[tabindex=""-1""]') || modal;



                        scroller.scrollTop = 0;



                    }



                }");



                await Task.Delay(250, ct);



            }



            catch { }







            // a) Seleção inteligente do currículo ideal entre os já carregados na conta do LinkedIn



            try



            {



                // Diagnóstico inicial e detecção robusta da seção de currículo estritamente dentro do modal



                bool hasDocSection = await page.EvaluateAsync<bool>(@"() => {



                    const modal = document.querySelector('[data-easy-apply-active-modal=""true""]')



                        || document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal, [data-test-modal-id=""easy-apply-modal""]')



                        || document.body;



                    if (!modal) return false;







                    const norm = (s) => (s || '').toLowerCase()



                        .replace(/[áàãâ]/g, 'a').replace(/[éê]/g, 'e').replace(/í/g, 'i')



                        .replace(/[óõô]/g, 'o').replace(/ú/g, 'u').replace(/ç/g, 'c')



                        .replace(/[^a-z0-9 ]/g, ' ').replace(/\s+/g, ' ').trim();







                    const fullModalText = norm((modal.innerText || '') + ' ' + (modal.textContent || ''));







                    // 1. Palavras-chave inconfundíveis de etapa de currículo



                    if (fullModalText.includes('curriculo') || 



                        fullModalText.includes('resume') || 



                        fullModalText.includes('carregar curriculo') || 



                        fullModalText.includes('upload resume') || 



                        fullModalText.includes('selecione ou carregue') ||



                        fullModalText.includes('doc docx ou pdf') ||



                        fullModalText.includes('menos de 2 mb') ||



                        fullModalText.includes('bruno nascimento') ||



                        fullModalText.includes('cv net') ||



                        fullModalText.includes('cv fullstack')) {



                        return true;



                    }







                    // 2. Elementos DOM específicos de currículo



                    if (modal.querySelector('input[type=""file""], .jobs-document-upload, [data-test-document-upload]')) {



                        return true;



                    }







                    return false;



                }");







                if (hasDocSection)



                {



                    AddLog($"📋 [ETAPA {step}] Seção de currículo confirmada no modal do LinkedIn.");







                    // Rolar explicitamente a seção de currículo para a visão central



                    await page.EvaluateAsync(@"() => {



                        const modal = document.querySelector('[data-easy-apply-active-modal=""true""]')



                            || document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal');



                        if (!modal) return;



                        const docSection = modal.querySelector('.jobs-document-upload, [data-test-document-upload], input[type=""file""], input[type=""radio""]')



                            || Array.from(modal.querySelectorAll('h2, h3, h4, legend, label, p, div')).find(el => {



                                const t = (el.innerText || '').toLowerCase().trim();



                                return t.includes('currículo') || t.includes('curriculo') || t.includes('resume') || t.includes('carregar');



                            });



                        if (docSection) {



                            docSection.scrollIntoView({ behavior: 'instant', block: 'center' });



                        }



                    }");



                    await Task.Delay(400, ct);







                    // Mapear minuciosamente todos os cards de currículo, inspecionando atributos e React props



                    var rawCards = await page.EvaluateAsync<JsonElement>(@"() => {



                        const modal = document.querySelector('[data-easy-apply-active-modal=""true""]')



                            || document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal, [data-test-modal-id=""easy-apply-modal""]')



                            || document.body;



                        if (!modal) return [];







                        // 1. Identificar todos os botões de rádio ou cartões de currículo no modal



                        let radios = Array.from(modal.querySelectorAll('input[type=""radio""], [role=""radio""]')).filter(r => {



                            const parentContainer = r.closest('li, fieldset, .jobs-document-upload, form, div') || r.parentElement;



                            const txt = (parentContainer?.innerText || '').toLowerCase();



                            return txt.includes('bruno') || txt.includes('.docx') || txt.includes('.pdf') || txt.includes('cv') || txt.includes('resume') || txt.includes('curriculo') || txt.includes('2026');



                        });







                        if (radios.length === 0) {



                            radios = Array.from(modal.querySelectorAll('.jobs-document-upload__item input[type=""radio""], [data-test-document-upload-item] input[type=""radio""], .jobs-resume-picker__resume input[type=""radio""]'));



                        }



                        if (radios.length === 0) {



                            radios = Array.from(modal.querySelectorAll('input[type=""radio""], [role=""radio""]'));



                        }







                        // Para cada rádio individual, identificar seu cartão isolado (garantindo 1 cartão por rádio, sem agrupar irmãos)



                        const uniqueCards = [];



                        for (const r of radios) {



                            let card = r.closest('li, .jobs-document-upload__item, [data-test-document-upload-item], .jobs-resume-picker__resume, label') || r.parentElement;



                            while (card && card.parentElement && card !== modal && card.querySelectorAll('input[type=""radio""], [role=""radio""]').length > 1) {



                                const directChild = Array.from(card.children).find(ch => ch.contains(r));



                                if (directChild) card = directChild;



                                else break;



                            }



                            if (card && !uniqueCards.includes(card)) {



                                uniqueCards.push(card);



                            }



                        }







                        // Fallback se não encontrou via rádios



                        if (uniqueCards.length === 0) {



                            const fallbackItems = Array.from(modal.querySelectorAll('.jobs-document-upload__item, [data-test-document-upload-item], .jobs-resume-picker__resume, li.jobs-document-upload__item'));



                            for (const item of fallbackItems) {



                                if (!uniqueCards.includes(item)) uniqueCards.push(item);



                            }



                        }







                        const results = [];



                        for (let i = 0; i < uniqueCards.length; i++) {



                            const card = uniqueCards[i];



                            let fullInfo = (card.innerText || '') + ' ' + (card.textContent || '');



                            let bestFullName = '';



                            let radioId = '';



                            let isChecked = false;







                            const radio = card.querySelector('input[type=""radio""], [role=""radio""]')



                                       || (card.id ? modal.querySelector(`input[type=""radio""][id='${CSS.escape(card.id)}']`) : null)



                                       || (card.getAttribute('for') ? document.getElementById(card.getAttribute('for')) : null);







                            if (radio) {



                                radioId = radio.id || '';



                                isChecked = radio.checked || radio.getAttribute('aria-checked') === 'true' || radio.classList.contains('checked');



                            }







                            if (!isChecked) {



                                if (card.getAttribute('aria-checked') === 'true' || card.classList.contains('selected') || card.classList.contains('checked')) {



                                    isChecked = true;



                                }



                                const checkedIcon = card.querySelector('[data-test-icon*=""check""], .artdeco-radio-button--checked, svg[data-supported-dps*=""radio-checked""]');



                                if (checkedIcon) isChecked = true;



                            }







                            // RAIO-X EM ATRIBUTOS: Inspecionar botão de download [⬇️] e atributos aria-label, title, download



                            const allNodes = [card, ...card.querySelectorAll('*')];



                            for (const node of allNodes) {



                                for (const attr of ['aria-label', 'title', 'download', 'href', 'value', 'data-test-document-name']) {



                                    const val = node.getAttribute(attr);



                                    if (val) {



                                        fullInfo += ' ' + val;



                                        const m = val.match(/Bruno_Nascimento_CV_[A-Za-z0-9_.]+\.docx/i) 



                                               || val.match(/CV_[A-Za-z0-9_.]+\.docx/i)



                                               || val.match(/[A-Za-z0-9_.]+\.docx/i);



                                        if (m && m[0] && (m[0].includes('CV') || m[0].includes('Bruno'))) {



                                            bestFullName = m[0];



                                        }



                                    }



                                }







                                // RAIO-X NO REACT FIBER / PROPS: Objeto original na memória do componente



                                for (const k of Object.keys(node)) {



                                    if (k.startsWith('__reactProps') || k.startsWith('__reactFiber')) {



                                        try {



                                            const jsonStr = JSON.stringify(node[k]);



                                            if (jsonStr && (jsonStr.includes('Bruno_Nascimento') || jsonStr.includes('.docx'))) {



                                                fullInfo += ' ' + jsonStr;



                                                const m = jsonStr.match(/Bruno_Nascimento_CV_[A-Za-z0-9_.]+\.docx/i)



                                                       || jsonStr.match(/CV_[A-Za-z0-9_.]+\.docx/i);



                                                if (m && m[0]) bestFullName = m[0];



                                            }



                                        } catch {}



                                    }



                                }



                            }







                            const customCardId = 'jobhunter-cv-card-' + i;



                            card.setAttribute('data-jobhunter-card-id', customCardId);







                            results.push({



                                index: i,



                                cardId: customCardId,



                                radioId: radioId,



                                fullInfo: fullInfo,



                                detectedFullName: bestFullName || fullInfo.split('\n')[0].trim(),



                                isChecked: isChecked



                            });



                        }







                        return results;



                    }");







                    var availableResumes = new List<(int Index, string CardId, string RadioId, string FullInfo, string DetectedFullName, bool IsChecked)>();



                    if (rawCards.ValueKind == JsonValueKind.Array)



                    {



                        foreach (var item in rawCards.EnumerateArray())



                        {



                            int idx = item.GetProperty("index").GetInt32();



                            string cardId = item.GetProperty("cardId").GetString() ?? "";



                            string radioId = item.GetProperty("radioId").GetString() ?? "";



                            string fullInfo = item.GetProperty("fullInfo").GetString() ?? "";



                            string detectedName = item.GetProperty("detectedFullName").GetString() ?? "";



                            bool isChecked = item.GetProperty("isChecked").GetBoolean();



                            availableResumes.Add((idx, cardId, radioId, fullInfo, detectedName, isChecked));



                        }



                    }







                    if (availableResumes.Any())



                    {



                        AddLog($"📋 [CURRÍCULOS NA CONTA] {availableResumes.Count} currículo(s) detectado(s) no modal do LinkedIn:");



                        foreach (var r in availableResumes)



                        {



                            string displayName = !string.IsNullOrWhiteSpace(r.DetectedFullName) ? r.DetectedFullName : r.FullInfo.Split('\n')[0].Trim();



                            if (displayName.Length > 65) displayName = displayName.Substring(0, 65) + "...";



                            AddLog($"   • {(r.IsChecked ? "[SELECIONADO ATUAL] " : "")}'{displayName}'");



                        }







                        // Encontrar o currículo que melhor corresponde à vaga:



                        string targetCvBase = Path.GetFileNameWithoutExtension(cvFileName).ToLowerInvariant();



                        bool targetIsEn = cvFileName.Contains("_EN", StringComparison.OrdinalIgnoreCase) || detectedLanguage == "EN";



                        bool targetIsAngular = cvFileName.Contains("Angular", StringComparison.OrdinalIgnoreCase) || detectedStack.Contains("Angular", StringComparison.OrdinalIgnoreCase);



                        bool targetIsReact = cvFileName.Contains("React", StringComparison.OrdinalIgnoreCase) || detectedStack.Contains("React", StringComparison.OrdinalIgnoreCase);



                        bool targetIsBackend = !targetIsAngular && !targetIsReact;







                        // FAIL-SAFE DE IDIOMA NO MODAL:



                        // Se o modal tem perguntas em inglês ou a vaga é internacional (ex: GeorgiaTEK, América Latina, LATAM),



                        // forçamos targetIsEn = true e atualizamos cvFileName para o correspondente _EN.docx!



                        string modalRawText = "";



                        try



                        {



                            modalRawText = await page.EvaluateAsync<string>(@"() => {



                                const modal = document.querySelector('[data-easy-apply-active-modal=""true""]')



                                    || document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal')



                                    || document.body;



                                return modal ? modal.innerText.toLowerCase() : '';



                            }");



                        }



                        catch { }







                        bool modalHasEnglishQuestions = 



                            modalRawText.Contains("how many years") ||



                            modalRawText.Contains("work experience") ||



                            modalRawText.Contains("years of experience") ||



                            modalRawText.Contains("additional questions") ||



                            modalRawText.Contains("english proficiency") ||



                            modalRawText.Contains("are you comfortable") ||



                            modalRawText.Contains("notice period") ||



                            (modalRawText.Contains("resume") && !modalRawText.Contains("currículo") && !modalRawText.Contains("curriculo"));







                        bool isInternationalJob =



                            (job.Company?.Contains("Hyqoo", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Company?.Contains("GeorgiaTEK", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Company?.Contains("Turing", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Company?.Contains("BairesDev", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Company?.Contains("Crossover", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Location?.Contains("América Latina", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Location?.Contains("Latin America", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Location?.Contains("LATAM", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Location?.Contains("Remote (Brazil)", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Location?.Contains("United States", StringComparison.OrdinalIgnoreCase) ?? false) ||



                            (job.Location?.Contains("Worldwide", StringComparison.OrdinalIgnoreCase) ?? false);







                        bool descriptionHasEnglishPhrases =



                            liveDescription.Contains("we are seeking", StringComparison.OrdinalIgnoreCase) ||



                            liveDescription.Contains("we are looking for", StringComparison.OrdinalIgnoreCase) ||



                            liveDescription.Contains("the ideal candidate", StringComparison.OrdinalIgnoreCase) ||



                            liveDescription.Contains("hands-on experience", StringComparison.OrdinalIgnoreCase) ||



                            liveDescription.Contains("remote (brazil)", StringComparison.OrdinalIgnoreCase) ||



                            liveDescription.Contains("enterprise web applications", StringComparison.OrdinalIgnoreCase);







                        if (!targetIsEn && (modalHasEnglishQuestions || isInternationalJob || descriptionHasEnglishPhrases))



                        {



                            targetIsEn = true;



                            detectedLanguage = "EN";



                            if (!cvFileName.EndsWith("_EN.docx", StringComparison.OrdinalIgnoreCase))



                            {



                                cvFileName = cvFileName.Replace(".docx", "_EN.docx");



                                targetCvBase = Path.GetFileNameWithoutExtension(cvFileName).ToLowerInvariant();



                                cvFullPath = Path.Combine(cvDir, cvFileName);



                                AddLog($"🌐 [FAIL-SAFE MODAL EN] Vaga internacional / Perguntas em inglês detectadas no modal! Redirecionando currículo para: {cvFileName}");



                            }



                        }







                        (int Index, string CardId, string RadioId, string FullInfo, string DetectedFullName, bool IsChecked)? bestCard = null;



                        int highestScore = -99999;







                        foreach (var card in availableResumes)



                        {



                            string text = $"{card.FullInfo} {card.DetectedFullName}".ToLowerInvariant();



                            int score = 0;







                            // 1. Match exato com o nome do arquivo alvo



                            if (text.Contains(targetCvBase) || text.Contains(targetCvBase.Replace("_", " ")))



                            {



                                score += 20000;



                            }







                            // 2. Pontuação por Stack:



                            if (targetIsReact)



                            {



                                if (text.Contains("react")) score += 10000;



                                if (text.Contains("angular")) score -= 10000;



                                if (text.Contains("backend") && !text.Contains("react")) score -= 10000;



                            }



                            else if (targetIsAngular)



                            {



                                if (text.Contains("angular")) score += 10000;



                                if (text.Contains("react")) score -= 10000;



                                if (text.Contains("backend") && !text.Contains("angular")) score -= 10000;



                            }



                            else // Backend



                            {



                                if (text.Contains("backend") || text.Contains("net_backend")) score += 10000;



                                if (text.Contains("angular")) score -= 10000;



                                if (text.Contains("react")) score -= 10000;



                            }







                            // 3. Pontuação por Idioma (Inglês vs Português):



                            bool cardIsEn = text.Contains("_en") || text.Contains(" en.") || text.Contains(" en ") || text.Contains("(en)") || text.Contains("english");



                            if (targetIsEn)



                            {



                                if (cardIsEn) score += 5000;



                                else score -= 5000;



                            }



                            else



                            {



                                if (!cardIsEn) score += 5000;



                                else score -= 5000;



                            }







                            // Penalizar se for CV genérico antigo



                            if (text.Contains("2026 (2)") || text.Contains("cv 2026")) score -= 15000;







                            if (score > highestScore)



                            {



                                highestScore = score;



                                bestCard = card;



                            }



                        }







                        if (bestCard.HasValue)



                        {



                            var winner = bestCard.Value;



                            string chosenName = !string.IsNullOrWhiteSpace(winner.DetectedFullName) ? winner.DetectedFullName : winner.FullInfo.Split('\n')[0].Trim();



                            if (chosenName.Length > 65) chosenName = chosenName.Substring(0, 65) + "...";



                            AddLog($"🎯 [MELHOR CORRESPONDÊNCIA] Escolhido: '{chosenName}' (Score: {highestScore}) para a vaga '{job.Title}' (Alvo: {cvFileName})");







                            // Clicar fisicamente no card escolhido com Playwright



                            bool cvClicked = false;



                            try



                            {



                                var cardLoc = page.Locator($"[data-jobhunter-card-id='{winner.CardId}']").First;



                                if (await cardLoc.CountAsync() > 0)



                                {



                                    await cardLoc.ScrollIntoViewIfNeededAsync();



                                    await cardLoc.ClickAsync();



                                    cvClicked = true;



                                }



                            }



                            catch { }







                            // Disparar também eventos DOM no rádio e label para garantir que o React atualize seu estado interno



                            await page.EvaluateAsync<bool>($@"() => {{



                                const card = document.querySelector(`[data-jobhunter-card-id='{winner.CardId}']`);



                                if (!card) return false;



                                card.click();



                                const radio = card.querySelector('input[type=""radio""], [role=""radio""]')



                                           || (card.getAttribute('for') ? document.getElementById(card.getAttribute('for')) : null);



                                if (radio) {{



                                    radio.checked = true;



                                    radio.click();



                                    radio.dispatchEvent(new Event('change', {{ bubbles: true }}));



                                    radio.dispatchEvent(new Event('input', {{ bubbles: true }}));



                                }}



                                const label = card.querySelector('label') || card.closest('label');



                                if (label) label.click();



                                return true;



                            }}");







                            AddLog(cvClicked 



                                ? $"✅ [CURRÍCULO ATIVADO] '{chosenName}' selecionado fisicamente com sucesso no LinkedIn!" 



                                : $"⚠️ [AVISO] Tentativa de ativação do currículo '{chosenName}' executada.");







                            await Task.Delay(1000, ct);







                            // Verificar se o card ficou com estado ativo



                            bool isNowChecked = await page.EvaluateAsync<bool>($@"() => {{



                                const card = document.querySelector(`[data-jobhunter-card-id='{winner.CardId}']`);



                                if (!card) return false;



                                const radio = card.querySelector('input[type=""radio""], [role=""radio""]');



                                if (radio && (radio.checked || radio.getAttribute('aria-checked') === 'true')) return true;



                                if (card.getAttribute('aria-checked') === 'true' || card.classList.contains('checked') || card.classList.contains('selected')) return true;



                                const checkedIcon = card.querySelector('[data-test-icon*=""check""], .artdeco-radio-button--checked, svg[data-supported-dps*=""radio-checked""]');



                                return checkedIcon !== null;



                            }}");







                            if (!isNowChecked)



                            {



                                AddLog("⚠️ [RE-CLIQUE] Re-aplicando clique direto no botão/rádio do card...");



                                try



                                {



                                    var cardLoc = page.Locator($"[data-jobhunter-card-id='{winner.CardId}']").First;



                                    var innerClickable = cardLoc.Locator("input, label, svg, div[class*='radio']").First;



                                    if (await innerClickable.CountAsync() > 0)



                                    {



                                        await innerClickable.ClickAsync(new() { Force = true });



                                    }



                                }



                                catch { }



                                await Task.Delay(800, ct);



                            }







                            try



                            {



                                await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "cv_step_debug.png") });



                            }



                            catch { }



                        }



                    }



                    else



                    {



                        // Fallback upload se não detectou nenhum card existente



                        var activeModalDoc = GetEasyApplyModal(page);



                        var fileInputs = await activeModalDoc.Locator("input[type='file']").AllAsync();



                        foreach (var fi in fileInputs)



                        {



                            if (File.Exists(cvFullPath))



                            {



                                AddLog($"📂 [UPLOAD FALLBACK] Anexando '{Path.GetFileName(cvFullPath)}' da máquina local...");



                                await fi.SetInputFilesAsync(cvFullPath);



                                AddLog($"✅ [CURRÍCULO ANEXADO] Arquivo carregado com sucesso!");



                                await Task.Delay(1500, ct);



                            }



                        }



                    }



                }



            }



            catch (Exception ex)



            {



                AddLog($"[AVISO CURRÍCULO] Detalhe na seleção do currículo: {ex.Message}");



            }







            // b.0) MOTOR DE PREENCHIMENTO DIRETO DOM (Executa preenchimento nativo e instantâneo de todos os campos)



            try



            {



                var domFillResult = await page.EvaluateAsync<JsonElement>(@"(cfg) => {



                    const norm = (s) => (s || '').toLowerCase()



                        .replace(/[áàãâ]/g, 'a').replace(/[éê]/g, 'e').replace(/í/g, 'i')



                        .replace(/[óõô]/g, 'o').replace(/ú/g, 'u').replace(/ç/g, 'c').replace(/ñ/g, 'n')



                        .replace(/[^a-z0-9 ]/g, ' ').replace(/\s+/g, ' ').trim();







                    const container = document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, [data-easy-apply-active-modal=""true""], form.jobs-easy-apply-form, .jobs-easy-apply-content, .jobs-easy-apply-modal, [role=""dialog""]')



                                   || document.body;







                    if (!container) return { success: false, count: 0, details: [] };







                    const details = [];







                    // 1. SELECTS / DROPDOWNS (apenas dentro do formulário Easy Apply!)



                    const selects = Array.from(container.querySelectorAll('select')).filter(sel => {



                        const id = (sel.id || '').toLowerCase();



                        const name = (sel.name || '').toLowerCase();



                        if (id.includes('language') || id.includes('idioma') || name.includes('language') || name.includes('idioma')) return false;



                        if (sel.closest('.global-footer, footer, #msg-overlay, .msg-overlay-list-bubble')) return false;



                        return true;



                    });



                    for (const sel of selects) {



                        const options = Array.from(sel.options).map(o => (o.text || o.value || '').trim()).filter(Boolean);



                        const validOptions = options.filter(o => {



                            const low = o.toLowerCase();



                            return !low.includes('selecionar') && !low.includes('select an') && !low.includes('selecione') && !low.includes('selecciona') && o !== '--' && o !== '-';



                        });



                        if (validOptions.length === 0) continue;







                        let labelTxt = '';



                        if (sel.id) {



                            try {



                                const l = document.getElementById(sel.id) ? (document.querySelector(`label[for='${CSS.escape(sel.id)}']`) || document.getElementById(sel.id).closest('label')) : null;



                                if (l) labelTxt += ' ' + l.innerText;



                            } catch(e){}



                        }



                        const pContainer = sel.closest('.jobs-easy-apply-form-section__grouping, .fb-dash-form-element, fieldset, div') || sel.parentElement;



                        if (pContainer) labelTxt += ' ' + pContainer.innerText;



                        const q = norm(labelTxt);







                        let chosen = null;



                        if (q.includes('codigo do pais') || q.includes('country code') || q.includes('phone code') || q.includes('dial') || q.includes('codigo') || validOptions.some(o => o.includes('+55') || o.toLowerCase().includes('brazil') || o.toLowerCase().includes('brasil'))) {



                            chosen = validOptions.find(o => o.includes('+55') || /brazil|brasil/i.test(o)) || validOptions[0];



                        } else if (q.includes('salar') || q.includes('pretens') || q.includes('compensation') || q.includes('expectation') || q.includes('annual') || q.includes('sueldo') || q.includes('rate') || q.includes('remuneracao')) {



                            chosen = validOptions.find(o => o.includes('30') || o.includes('40') || o.includes('50') || o.toLowerCase().includes('30k') || o.toLowerCase().includes('40k') || o.includes('25')) || validOptions[0];



                        } else if (q.includes('hear about') || q.includes('como soube') || q.includes('source') || q.includes('refer')) {



                            chosen = validOptions.find(o => /linkedin|internet|job board|online|website|other|outro/i.test(o)) || validOptions[0];



                        } else if (q.includes('experienc') || q.includes('ano') || q.includes('year') || q.includes('cuanto')) {



                            if (q.includes('kubernetes') || q.includes('k8s')) {



                                chosen = validOptions.find(o => /^0\b|0 ano|0 year|none|nenhum|no experience/i.test(o)) || validOptions[0];



                            } else if (q.includes('mongo')) {



                                chosen = validOptions.find(o => /^1\b|1 ano|1 year|0-1|1-2/i.test(o)) || validOptions[0];



                            } else {



                                chosen = validOptions.find(o => /^4\b|4 ano|4 year|3-5|3 a 5|2-4|4\+/i.test(o)) || validOptions.find(o => /^3\b|^2\b/i.test(o)) || validOptions[0];



                            }



                        } else if (q.includes('ingles') || q.includes('english') || q.includes('idioma')) {



                            // REGRA DO USUÁRIO: Use sempre 'Intermediário' / 'Intermediate' / 'Intermedio'. NUNCA use 'Native or bilingual' nem 'Ninguno'.



                            chosen = validOptions.find(o => /intermedi|intermedio|b1|b2|working|conversac/i.test(o)) 



                                     || validOptions.find(o => /avanc|advanced|fluent/i.test(o)) 



                                     || validOptions.find(o => !/native|bilingual|ninguno|none/i.test(o)) 



                                     || validOptions[0];



                        } else if (validOptions.some(o => /yes|sim|si/i.test(o))) {



                            const isNo = q.includes('visto') || q.includes('patrocinio') || q.includes('sponsor') || q.includes('visa') || q.includes('deficiencia') || q.includes('crime') || q.includes('disability') || q.includes('require sponsorship') || q.includes('kubernetes') || q.includes('k8s');



                            chosen = isNo ? validOptions.find(o => /no|nao/i.test(o)) : validOptions.find(o => /yes|sim|si/i.test(o));



                        }







                        if (!chosen) chosen = validOptions[0];







                        if (chosen) {



                            const optElem = Array.from(sel.options).find(o => (o.text || '').trim() === chosen || (o.value || '').trim() === chosen);



                            if (optElem) sel.value = optElem.value;



                            else sel.selectedIndex = Math.max(1, sel.selectedIndex);



                            sel.dispatchEvent(new Event('change', { bubbles: true }));



                            sel.dispatchEvent(new Event('input', { bubbles: true }));



                            details.push(`Dropdown '${q.substring(0, 30)}' -> '${chosen}'`);



                        }



                    }







                    // 2. INPUTS (Texto, URL, Telefone, Salário, Anos)



                    const inputs = Array.from(container.querySelectorAll('input:not([type=""hidden""]):not([type=""radio""]):not([type=""checkbox""]):not([type=""file""]):not([type=""submit""]):not([type=""button""]), textarea'));



                    for (const inp of inputs) {



                        let labelTxt = '';



                        if (inp.id) {



                            try {



                                const l = document.getElementById(inp.id) ? (document.querySelector(`label[for='${CSS.escape(inp.id)}']`) || document.getElementById(inp.id).closest('label')) : null;



                                if (l) labelTxt += ' ' + l.innerText;



                            } catch(e){}



                        }



                        const pContainer = inp.closest('.jobs-easy-apply-form-section__grouping, .fb-dash-form-element, fieldset, div') || inp.parentElement;



                        if (pContainer) labelTxt += ' ' + pContainer.innerText;



                        if (inp.getAttribute('aria-label')) labelTxt += ' ' + inp.getAttribute('aria-label');



                        if (inp.getAttribute('placeholder')) labelTxt += ' ' + inp.getAttribute('placeholder');



                        const q = norm(labelTxt);



                        const curVal = inp.value || '';



                        const isReq = inp.hasAttribute('required') || inp.getAttribute('aria-required') === 'true' || (pContainer && pContainer.innerText.includes('*'));







                        if (curVal && (q.includes('nome') || q.includes('name') || q.includes('email'))) continue;







                        let fillVal = null;



                        if ((q.includes('linkedin') || q.includes('profile') || inp.type === 'url') && !q.includes('ano') && !q.includes('year') && !q.includes('experienc') && !q.includes('how many') && inp.type !== 'number') {



                            fillVal = cfg.linkedin || '';



                        } else if ((q.includes('github') || q.includes('portfolio') || q.includes('site') || q.includes('website')) && !q.includes('ano') && !q.includes('year') && !q.includes('experienc') && !q.includes('how many') && inp.type !== 'number') {



                            fillVal = cfg.linkedin || '';



                        } else if (q.includes('telefone') || q.includes('phone') || q.includes('celular') || q.includes('mobile')) {



                            if (!curVal) fillVal = cfg.phone || '';



                        } else if (q.includes('salar') || q.includes('pretens') || q.includes('compensation') || q.includes('remuner') || q.includes('sueldo') || q.includes('tarifa') || q.includes('expectativa') || q.includes('rate') || q.includes('remuneracao')) {



                            if (q.includes('hour') || q.includes('hora') || q.includes('/hr') || q.includes('ph')) {



                                fillVal = '25';



                            } else if (q.includes('year') || q.includes('ano') || q.includes('annual') || q.includes('anual') || q.includes('k/yr')) {



                                fillVal = '35000';



                            } else if (q.includes('usd') || q.includes('dollar') || q.includes('dolar') || q.includes('$')) {



                                fillVal = '2500';



                            } else {



                                fillVal = cfg.salaryClt || '';



                            }



                        } else if (inp.tagName === 'TEXTAREA' 



                            || q.includes('minimo') || q.includes('caracter') || q.includes('minimum')



                            || q.includes('carta') || q.includes('cover') || q.includes('apresenta') 



                            || q.includes('por que') || q.includes('why') || q.includes('resumo') || q.includes('summary')



                            || q.includes('sobre voce') || q.includes('about you') || q.includes('fale sobre')



                            || q.includes('mensagem') || q.includes('message') || q.includes('ideal') || q.includes('nota') || q.includes('note')



                            || inp.getAttribute('minlength') !== null) {



                            fillVal = 'Profissional com sólida experiência em desenvolvimento de software com o ecossistema .NET, C#, ASP.NET Core e APIs RESTful, focado em código limpo, boas práticas e entregas de valor para a equipe.';



                        } else if (q.includes('kubernetes') || q.includes('k8s')) {



                            // REGRA DO USUÁRIO: Nunca marque experiência em Kubernetes (0 anos / Não)



                            fillVal = '0';



                        } else if (q.includes('mongo') || q.includes('mongodb')) {



                            // REGRA DO USUÁRIO: MongoDB = 1 ano. Nunca preencha 4.



                            fillVal = '1';



                        } else if (q.includes('ingles') || q.includes('english') || q.includes('idioma')) {



                            // REGRA DO USUÁRIO: Para nível de inglês, use sempre 'Intermediário' / 'Intermediate' / 'Intermedio'.



                            fillVal = (q.includes('english') || q.includes('level')) ? 'Intermediate' : 'Intermediário';



                        } else if (q.includes('react') || q.includes('angular')) {



                            fillVal = '2';



                        } else if (q.includes('javascript') || q.includes('c#') || q.includes('csharp') || q.includes('.net') || q.includes('dotnet') || q.includes('sql') || q.includes('docker') || q.includes('github') || q.includes('git') || q.includes('software') || q.includes('experienc') || q.includes('ano') || q.includes('year') || q.includes('cuanto') || q.includes('how many')) {



                            fillVal = '4';



                        } else if (q.includes('cidade') || q.includes('city') || q.includes('location') || q.includes('reside')) {



                            if (!curVal) fillVal = cfg.city || '';



                        } else if (q.includes('disponib') || q.includes('horario') || q.includes('huso') || q.includes('incorporac')) {



                            fillVal = 'Inmediata';



                        } else if (((q.includes('referencia') || q.includes('indicacao') || q.includes('indicado') || q.includes('quem indicou') || q.includes('referred')) && !q.includes('preferencial'))) {



                            if (!curVal && isReq) fillVal = 'N/A';



                        } else if (!curVal && isReq) {



                            fillVal = inp.type === 'number' ? '4' : 'Sim';



                        }







                        if (fillVal !== null && (!curVal || fillVal !== curVal)) {



                            try {



                                const proto = (inp.tagName === 'TEXTAREA' || inp.tagName?.toLowerCase() === 'textarea')



                                    ? window.HTMLTextAreaElement.prototype



                                    : window.HTMLInputElement.prototype;



                                const nativeSetter = Object.getOwnPropertyDescriptor(proto, 'value')?.set;



                                if (nativeSetter) nativeSetter.call(inp, fillVal);



                                else inp.value = fillVal;



                            } catch(e) {



                                inp.value = fillVal;



                            }



                            inp.dispatchEvent(new Event('input', { bubbles: true }));



                            inp.dispatchEvent(new Event('change', { bubbles: true }));



                            inp.dispatchEvent(new Event('blur', { bubbles: true }));



                            details.push(`Input '${q.substring(0, 30)}' -> '${fillVal}'`);



                        }



                    }







                    // 3. RADIOS (fieldset / radiogroup)



                    const fieldsets = Array.from(container.querySelectorAll('fieldset, [role=""radiogroup""]'));



                    for (const fs of fieldsets) {



                        const q = norm(fs.innerText || '');



                        const isNo = q.includes('visto') || q.includes('patrocinio') || q.includes('sponsor') || q.includes('visa') || q.includes('deficiencia') || q.includes('crime') || q.includes('require sponsorship') || q.includes('disability') || q.includes('kubernetes') || q.includes('k8s');



                        const targetVal = isNo ? 'no' : 'yes';







                        const radios = Array.from(fs.querySelectorAll('input[type=""radio""], label'));



                        const found = radios.find(r => {



                            const t = norm(r.innerText || r.value || '');



                            return targetVal === 'yes' ? (t === 'sim' || t === 'yes' || t === 'si' || t.startsWith('sim') || t.startsWith('yes') || t.startsWith('si')) : (t === 'nao' || t === 'no');



                        });







                        if (found) {



                            found.scrollIntoView({ block: 'center' });



                            found.click();



                            if (found.tagName.toLowerCase() === 'input') {



                                found.checked = true;



                                found.dispatchEvent(new Event('input', { bubbles: true }));



                                found.dispatchEvent(new Event('change', { bubbles: true }));



                                const lbl = document.querySelector(`label[for='${CSS.escape(found.id)}']`) || found.closest('label');



                                if (lbl) lbl.click();



                            } else {



                                const rInp = found.querySelector('input[type=""radio""]') || (found.getAttribute('for') ? document.getElementById(found.getAttribute('for')) : null);



                                if (rInp) {



                                    rInp.checked = true;



                                    rInp.dispatchEvent(new Event('input', { bubbles: true }));



                                    rInp.dispatchEvent(new Event('change', { bubbles: true }));



                                }



                            }



                            details.push(`Radio '${q.substring(0, 30)}' -> '${targetVal.toUpperCase()}'`);



                        }



                    }







                    return { success: true, count: details.length, details: details };
                }", new
                {
                    linkedin = profile.DadosPessoais.LinkedIn,
                    phone = profile.DadosPessoais.Telefone,
                    salaryClt = profile.Expectativas.PretensaoSalarialCLT,
                    city = profile.DadosPessoais.Cidade
                });







                if (domFillResult.TryGetProperty("details", out var dArray) && dArray.GetArrayLength() > 0)



                {



                    AddLog($"⚡ [DOM AUTO-FILL] {dArray.GetArrayLength()} campo(s) preenchido(s) automaticamente:");



                    foreach (var item in dArray.EnumerateArray())



                    {



                        AddLog($"   ✔️ {item.GetString()}");



                    }



                }



            }



            catch (Exception ex)



            {



                AddLog($"[AVISO DOM AUTO-FILL] {ex.Message}");



            }







            // b) Preencher campos de texto e numéricos com extração inteligente de contexto



            try



            {



                activeModal = await EnsureAndGetEasyApplyModalAsync(page);



                var inputs = await activeModal.Locator("input[type='text'], input[type='number'], input[type='tel'], input[type='url'], input[type='email'], input:not([type]), textarea").AllAsync();



                AddLog($"📋 [ETAPA {step}] Detectados {inputs.Count} campo(s) de entrada de texto/url no modal.");



                foreach (var input in inputs)



                {



                    try { await input.ScrollIntoViewIfNeededAsync(); } catch { }



                    string currentVal = await input.InputValueAsync();



                    string rawContext = "";



                    string inputType = "text";



                    bool isRequired = false;







                    try



                    {



                        var meta = await input.EvaluateAsync<JsonElement>(@"el => {



                            let txt = '';



                            if (el.id) {



                                try {



                                    const l = document.querySelector(`label[for='${CSS.escape(el.id)}']`);



                                    if (l) txt += ' ' + l.innerText;



                                } catch(e) {}



                            }



                            const container = el.closest('.jobs-easy-apply-form-section__grouping, .fb-dash-form-element, div[data-test-form-element], label, fieldset') || el.parentElement;



                            if (container) txt += ' ' + container.innerText;



                            if (el.getAttribute('aria-label')) txt += ' ' + el.getAttribute('aria-label');



                            if (el.getAttribute('placeholder')) txt += ' ' + el.getAttribute('placeholder');



                            



                            const req = el.hasAttribute('required') || el.getAttribute('aria-required') === 'true' || (container && container.innerText.includes('*'));



                            return {



                                context: txt,



                                type: el.getAttribute('type') || (el.tagName.toLowerCase() === 'textarea' ? 'textarea' : 'text'),



                                isRequired: req



                            };



                        }");







                        rawContext = meta.GetProperty("context").GetString() ?? "";



                        inputType = meta.GetProperty("type").GetString() ?? "text";



                        isRequired = meta.GetProperty("isRequired").GetBoolean();



                    }



                    catch { }







                    string question = NormalizeQuestionText(rawContext);







                    // Se campo já tem valor de contato/nome, não sobrescrever



                    if (!string.IsNullOrEmpty(currentVal) && (question.Contains("nome") || question.Contains("name") || question.Contains("email")))



                        continue;







                    if (question.Contains("telefone") || question.Contains("phone") || question.Contains("celular") || question.Contains("mobile") || question.Contains("contato"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                            await HumanTypeAsync(input, profile.DadosPessoais.Telefone, ct);



                    }



                    else if (question.Contains("pretens") || question.Contains("salar") || question.Contains("remuner") || question.Contains("salary") || question.Contains("compensation") || question.Contains("expectativa"))



                    {



                        await HumanTypeAsync(input, profile.Expectativas.PretensaoSalarialCLT, ct);



                    }



                    else if (question.Contains("linkedin") || question.Contains("profile") || inputType == "url")



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, profile.DadosPessoais.LinkedIn, ct);



                            AddLog($"   ✔️ [LINKEDIN URL] Preenchido perfil '{profile.DadosPessoais.LinkedIn}'");



                        }



                    }



                    else if ((question.Contains("github") || question.Contains("git") || question.Contains("portfolio") || question.Contains("site") || question.Contains("website")) && !question.Contains("ano") && !question.Contains("year") && !question.Contains("experienc") && !question.Contains("how many") && inputType != "number")



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, profile.DadosPessoais.LinkedIn, ct);



                            AddLog($"   ✔️ [PORTFÓLIO] Preenchido link '{profile.DadosPessoais.LinkedIn}'");



                        }



                    }



                    else if (question.Contains("javascript") || question.Contains(" js") || question.Contains("typescript") || question.Contains(" ts") || question.Contains("html") || question.Contains("html5") || question.Contains("css") || question.Contains("material-ui") || question.Contains("material ui") || question.Contains("mui") || question.Contains("frontend") || question.Contains("front-end") || question.Contains("bootstrap") || question.Contains("tailwind"))



                    {



                        await HumanTypeAsync(input, profile.TempoExperienciaAnos.React.ToString(), ct);



                        AddLog($"   ✔️ [CAMPO FORMULÁRIO] Experiência Frontend/JS preenchida como '{profile.TempoExperienciaAnos.React}'");



                    }



                    else if (question.Contains("react") || question.Contains("nextjs") || question.Contains("redux"))



                    {



                        await HumanTypeAsync(input, profile.TempoExperienciaAnos.React.ToString(), ct);



                        AddLog($"   ✔️ [CAMPO FORMULÁRIO] Experiência React preenchida como '{profile.TempoExperienciaAnos.React}'");



                    }



                    else if (question.Contains("angular") || question.Contains("rxjs"))



                    {



                        await HumanTypeAsync(input, profile.TempoExperienciaAnos.Angular.ToString(), ct);



                        AddLog($"   ✔️ [CAMPO FORMULÁRIO] Experiência Angular preenchida como '{profile.TempoExperienciaAnos.Angular}'");



                    }



                    else if (question.Contains("c#") || question.Contains("csharp") || question.Contains(".net") || question.Contains("dotnet") || question.Contains("asp.net") || question.Contains("entity framework") || question.Contains("ef core"))



                    {



                        await HumanTypeAsync(input, profile.TempoExperienciaAnos.CSharp.ToString(), ct);



                        AddLog($"   ✔️ [CAMPO FORMULÁRIO] Experiência .NET/C# preenchida como '{profile.TempoExperienciaAnos.CSharp}'");



                    }



                    else if (question.Contains("sql") || question.Contains("database") || question.Contains("banco") || question.Contains("t-sql"))



                    {



                        await HumanTypeAsync(input, profile.TempoExperienciaAnos.SQLServer.ToString(), ct);



                        AddLog($"   ✔️ [CAMPO FORMULÁRIO] Experiência SQL Server preenchida como '{profile.TempoExperienciaAnos.SQLServer}'");



                    }



                    else if (question.Contains("kubernetes") || question.Contains("k8s"))



                    {



                        await HumanTypeAsync(input, "0", ct);



                        AddLog($"   ✔️ [CAMPO FORMULÁRIO] Experiência Kubernetes preenchida como '0' (Candidato não possui experiência)");



                    }



                    else if (question.Contains("mongo") || question.Contains("mongodb"))



                    {



                        await HumanTypeAsync(input, "1", ct);



                        AddLog($"   ✔️ [CAMPO FORMULÁRIO] Experiência MongoDB preenchida como '1' ano");



                    }



                    else if (question.Contains("docker") || question.Contains("container") || question.Contains("devops") || question.Contains("git") || question.Contains("github"))



                    {



                        await HumanTypeAsync(input, profile.TempoExperienciaAnos.Docker.ToString(), ct);



                        AddLog($"   ✔️ [CAMPO FORMULÁRIO] Experiência Git/Docker/DevOps preenchida como '{profile.TempoExperienciaAnos.Docker}'");



                    }



                    else if (question.Contains("software") || question.Contains("development") || question.Contains("desenvolvimento") || question.Contains("developer") || question.Contains("programador") || question.Contains("engenharia") || question.Contains("engineering"))



                    {



                        await HumanTypeAsync(input, profile.TempoExperienciaAnos.CSharp.ToString(), ct);



                        AddLog($"   ✔️ [CAMPO FORMULÁRIO] Anos Desenvolvimento Software preenchidos como '{profile.TempoExperienciaAnos.CSharp}'");



                    }



                    else if (question.Contains("ano") || question.Contains("anos") || question.Contains("year") || question.Contains("years") || question.Contains("experiencia") || question.Contains("experience") || question.Contains("cuanto") || question.Contains("cuantos") || question.Contains("how many"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, profile.TempoExperienciaAnos.CSharp.ToString(), ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Anos de Experiência Geral preenchidos como '{profile.TempoExperienciaAnos.CSharp}'");



                        }



                    }



                    else if (question.Contains("cidade") || question.Contains("city") || question.Contains("localidade") || question.Contains("location") || question.Contains("reside") || question.Contains("endereco") || question.Contains("mora"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, profile.DadosPessoais.Cidade, ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Cidade de residência preenchida como '{profile.DadosPessoais.Cidade}'");



                        }



                    }



                    else if (question.Contains("ingles") || question.Contains("english") || question.Contains("idioma"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            string engVal = question.Contains("english") || question.Contains("level") ? "Intermediate" : "Intermediário";



                            await HumanTypeAsync(input, engVal, ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Nível de Inglês preenchido como '{engVal}'");



                        }



                    }



                    else if (inputType == "textarea" || question.Contains("minimo") || question.Contains("caracter") || question.Contains("minimum") || question.Contains("carta") || question.Contains("apresenta") || question.Contains("por que") || question.Contains("why") || question.Contains("resumo") || question.Contains("summary") || question.Contains("mensagem") || question.Contains("message") || question.Contains("ideal") || question.Contains("nota") || question.Contains("note") || question.Contains("sobre voce") || question.Contains("about you") || question.Contains("cover letter"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            string textToUse = (question.Contains("english") || question.Contains("why") || question.Contains("about you") || question.Contains("cover letter"))



                                ? profile.SobreMimEN



                                : profile.SobreMim;



                            await HumanTypeAsync(input, textToUse, ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Carta de apresentação / Sobre mim preenchida com perfil profissional autêntico.");



                        }



                    }



                    else if (question.Contains("empresa atual") || question.Contains("current company") || question.Contains("empregador") || question.Contains("employer") || question.Contains("empresa onde trabalha"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, profile.HistoricoProfissional.EmpresaAtual, ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Empresa atual preenchida como '{profile.HistoricoProfissional.EmpresaAtual}'");



                        }



                    }



                    else if (question.Contains("empresa anterior") || question.Contains("previous company") || question.Contains("ultima empresa") || question.Contains("última empresa"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, profile.HistoricoProfissional.EmpresaAnterior, ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Empresa anterior preenchida como '{profile.HistoricoProfissional.EmpresaAnterior}'");



                        }



                    }



                    else if (question.Contains("universidade") || question.Contains("faculdade") || question.Contains("university") || question.Contains("college") || question.Contains("instituicao de ensino") || question.Contains("escola"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, profile.Educacao.Faculdade, ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Instituição de ensino preenchida como '{profile.Educacao.Faculdade}'");



                        }



                    }



                    else if (question.Contains("curso superior") || question.Contains("graduacao") || question.Contains("graduação") || question.Contains("degree") || question.Contains("major"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, profile.Educacao.CursoSuperior, ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Curso/Graduação preenchido como '{profile.Educacao.CursoSuperior}'");



                        }



                    }



                    else if (question.Contains("tms") || question.Contains("wms") || (question.Contains("logistica") && !question.Contains("ano")))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, "Sim, possuo ampla vivência em sistemas de TMS (gestão de transportes) e WMS atuando na Mantran e Datalogística.", ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Experiência em Logística (TMS/WMS) preenchida com histórico real.");



                        }



                    }



                    else if (question.Contains("aviso") || question.Contains("notice") || question.Contains("disponib") || question.Contains("start date") || question.Contains("disponible") || question.Contains("inicio"))



                    {



                        if (string.IsNullOrEmpty(currentVal))



                        {



                            await HumanTypeAsync(input, "Imediata / Immediate", ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Disponibilidade preenchida como 'Imediata / Immediate'");



                        }



                    }



                    else if (((question.Contains("referencia") || question.Contains("indicacao") || question.Contains("indicado") || question.Contains("quem indicou")) && !question.Contains("preferencial")))



                    {



                        if (string.IsNullOrEmpty(currentVal) && isRequired)



                        {



                            await HumanTypeAsync(input, "N/A", ct);



                            AddLog($"   ✔️ [CAMPO FORMULÁRIO] Indicação/Referência preenchida como 'N/A'");



                        }



                    }



                    else if (string.IsNullOrEmpty(currentVal) && isRequired)



                    {



                        string fallbackValue = "";



                        if (_deepSeekService.IsConfigured)



                        {



                            try



                            {



                                fallbackValue = await _deepSeekService.AnswerFormQuestionAsync(question, inputType, job.Title, profile, msg => AddLog(msg), ct) ?? "";



                            }



                            catch { }



                        }







                        if (string.IsNullOrEmpty(fallbackValue))



                        {



                            fallbackValue = (inputType == "number" || question.Contains("quant") || question.Contains("cuant") || question.Contains("num")) 



                                ? profile.TempoExperienciaAnos.CSharp.ToString() 



                                : "Sim";



                            AddLog($"   🤖 [HEURÍSTICA] Campo obrigatório '{question.Substring(0, Math.Min(question.Length, 35))}' respondido com '{fallbackValue}'");



                        }



                        else



                        {



                            AddLog($"   🧠 [DEEPSEEK RESPOSTA] '{fallbackValue}' para '{question.Substring(0, Math.Min(question.Length, 35))}'");



                        }



                        await HumanTypeAsync(input, fallbackValue, ct);



                    }



                }



            }



            catch { }







            // c) Selecionar rádios comuns (Sim/Não, Yes/No, Sí/No em Espanhol)



            try



            {



                var radioGroups = await activeModal.Locator("fieldset, div[role='radiogroup']").AllAsync();



                AddLog($"📋 [ETAPA {step}] Detectados {radioGroups.Count} grupo(s) de opções (rádios) no modal.");



                foreach (var group in radioGroups)



                {



                    try { await group.ScrollIntoViewIfNeededAsync(); } catch { }



                    string rawGroupText = await group.InnerTextAsync();



                    string groupText = NormalizeQuestionText(rawGroupText);



                    



                    // Respostas Negativas Específicas (Visto, patrocínio, deficiência, antecedentes criminais, kubernetes sem experiência)



                    bool shouldBeNo = groupText.Contains("visto") || groupText.Contains("patrocinio") || 



                                      groupText.Contains("sponsor") || groupText.Contains("sponsorship") || groupText.Contains("visa") ||



                                      groupText.Contains("deficiencia") || groupText.Contains("disability") || groupText.Contains("discapacidad") ||



                                      groupText.Contains("crime") || groupText.Contains("criminal") || groupText.Contains("delito") ||



                                      groupText.Contains("conden") || groupText.Contains("kubernetes") || groupText.Contains("k8s");







                    bool selectYes = !shouldBeNo;







                    if (selectYes)



                    {



                        var clickedYes = await group.EvaluateAsync<bool>(@"el => {



                            const radios = Array.from(el.querySelectorAll('input[type=""radio""], label'));



                            const target = radios.find(r => {



                                const txt = (r.innerText || r.value || '').trim().toLowerCase();



                                return txt === 'sim' || txt === 'yes' || txt === 'sí' || txt === 'si';



                            });



                            if (target) {



                                target.scrollIntoView({ block: 'center' });



                                target.click();



                                if (target.tagName.toLowerCase() === 'input') {



                                    target.checked = true;



                                    target.dispatchEvent(new Event('change', { bubbles: true }));



                                }



                                return true;



                            }



                            return false;



                        }");







                        if (clickedYes)



                        {



                            AddLog($"   ✔️ [RESPOSTA SIM] Selecionado 'Sim/Yes'");



                        }



                        else



                        {



                            var yesRadio = group.Locator("label:has-text('Sim'), label:has-text('Yes'), label:has-text('Sí'), label:has-text('Si'), input[value='Yes'], input[value='Sim']").First;



                            if (await yesRadio.CountAsync() > 0)



                            {



                                await yesRadio.ScrollIntoViewIfNeededAsync();



                                await yesRadio.ClickAsync(new() { Force = true });



                                AddLog($"   ✔️ [RESPOSTA SIM] Selecionado 'Sim/Yes' via Playwright");



                            }



                        }



                    }



                    else



                    {



                        var clickedNo = await group.EvaluateAsync<bool>(@"el => {



                            const radios = Array.from(el.querySelectorAll('input[type=""radio""], label'));



                            const target = radios.find(r => {



                                const txt = (r.innerText || r.value || '').trim().toLowerCase();



                                return txt === 'nao' || txt === 'não' || txt === 'no';



                            });



                            if (target) {



                                target.scrollIntoView({ block: 'center' });



                                target.click();



                                if (target.tagName.toLowerCase() === 'input') {



                                    target.checked = true;



                                    target.dispatchEvent(new Event('change', { bubbles: true }));



                                }



                                return true;



                            }



                            return false;



                        }");







                        if (clickedNo)



                        {



                            AddLog($"   ✔️ [RESPOSTA NÃO] Selecionado 'Não/No'");



                        }



                        else



                        {



                            var noRadio = group.Locator("label:has-text('Não'), label:has-text('Nao'), label:has-text('No'), input[value='No'], input[value='Não']").First;



                            if (await noRadio.CountAsync() > 0)



                            {



                                await noRadio.ScrollIntoViewIfNeededAsync();



                                await noRadio.ClickAsync(new() { Force = true });



                                AddLog($"   ✔️ [RESPOSTA NÃO] Selecionado 'Não/No' via Playwright");



                            }



                        }



                    }



                }



            }



            catch { }







            // c.2) Dropdowns de seleção (<select>) inteligentes e resilientes



            try



            {



                var selects = await activeModal.Locator("select").AllAsync();



                AddLog($"📋 [ETAPA {step}] Detectados {selects.Count} dropdown(s) (<select>) no modal.");



                foreach (var sel in selects)



                {



                    try { await sel.ScrollIntoViewIfNeededAsync(); } catch { }



                    var optTexts = (await sel.Locator("option").AllInnerTextsAsync())



                        .Select(o => o.Trim())



                        .Where(o => !string.IsNullOrEmpty(o))



                        .ToList();







                    if (!optTexts.Any()) continue;







                    string selContext = "";



                    try



                    {



                        selContext = await sel.EvaluateAsync<string>(@"el => {



                            let txt = '';



                            if (el.id) {



                                try {



                                    const l = document.querySelector(`label[for='${CSS.escape(el.id)}']`);



                                    if (l) txt += ' ' + l.innerText;



                                } catch(e) {}



                            }



                            const container = el.closest('.jobs-easy-apply-form-section__grouping, .fb-dash-form-element, div[data-test-form-element], label, fieldset') || el.parentElement;



                            if (container) txt += ' ' + container.innerText;



                            if (el.getAttribute('aria-label')) txt += ' ' + el.getAttribute('aria-label');



                            return txt;



                        }");



                    }



                    catch { }







                    string selQuestion = NormalizeQuestionText(selContext);







                    var validOptions = optTexts.Where(o => 



                        !o.Equals("Selecionar opção", StringComparison.OrdinalIgnoreCase) &&



                        !o.Equals("Select an option", StringComparison.OrdinalIgnoreCase) &&



                        !o.Equals("Selecione", StringComparison.OrdinalIgnoreCase) &&



                        !o.Equals("Select", StringComparison.OrdinalIgnoreCase) &&



                        !o.Equals("--", StringComparison.OrdinalIgnoreCase) &&



                        !o.Equals("-", StringComparison.OrdinalIgnoreCase) &&



                        !o.StartsWith("Select", StringComparison.OrdinalIgnoreCase)



                    ).ToList();







                    if (!validOptions.Any()) continue;







                    string? selectedOption = null;







                    // 1. Salário / Pretensão salarial



                    if (selQuestion.Contains("salar") || selQuestion.Contains("pretens") || selQuestion.Contains("compensation") || selQuestion.Contains("remuner") || selQuestion.Contains("expectation"))



                    {



                        selectedOption = validOptions.FirstOrDefault(o => o.Contains("30") || o.Contains("40") || o.Contains("50") || o.Contains("30k") || o.Contains("40k") || o.Contains("50k"))



                                       ?? validOptions.FirstOrDefault();



                    }



                    // 2. Como soube / Referral



                    else if (selQuestion.Contains("hear about") || selQuestion.Contains("como soube") || selQuestion.Contains("source") || selQuestion.Contains("encontrou") || selQuestion.Contains("refer"))



                    {



                        selectedOption = validOptions.FirstOrDefault(o => 



                            o.Contains("LinkedIn", StringComparison.OrdinalIgnoreCase) || 



                            o.Contains("Internet", StringComparison.OrdinalIgnoreCase) || 



                            o.Contains("Job Board", StringComparison.OrdinalIgnoreCase) || 



                            o.Contains("Online", StringComparison.OrdinalIgnoreCase) || 



                            o.Contains("Website", StringComparison.OrdinalIgnoreCase) ||



                            o.Contains("Outro", StringComparison.OrdinalIgnoreCase) ||



                            o.Contains("Other", StringComparison.OrdinalIgnoreCase))



                            ?? validOptions.FirstOrDefault();



                    }



                    // 3. Anos de experiência (com regras estritas para Kubernetes e MongoDB)



                    else if (selQuestion.Contains("experienc") || selQuestion.Contains("ano") || selQuestion.Contains("year"))



                    {



                        if (selQuestion.Contains("kubernetes") || selQuestion.Contains("k8s"))



                        {



                            selectedOption = validOptions.FirstOrDefault(o => o.StartsWith("0") || o.Contains("0 ano") || o.Contains("0 year") || o.Equals("None", StringComparison.OrdinalIgnoreCase) || o.Equals("Nenhum", StringComparison.OrdinalIgnoreCase) || o.Equals("Não", StringComparison.OrdinalIgnoreCase) || o.Equals("No", StringComparison.OrdinalIgnoreCase))



                                           ?? validOptions.FirstOrDefault(o => o.Contains("0"));



                        }



                        else if (selQuestion.Contains("mongo") || selQuestion.Contains("mongodb"))



                        {



                            selectedOption = validOptions.FirstOrDefault(o => o.StartsWith("1") || o.Contains("1 ano") || o.Contains("1 year") || o.Contains("1-") || o.Contains("Até 1") || o.Contains("1 a 2"))



                                           ?? validOptions.FirstOrDefault(o => o.Contains("1"));



                        }



                        else



                        {



                            selectedOption = validOptions.FirstOrDefault(o => o.StartsWith("4") || o.Contains("4 ano") || o.Contains("4 year") || o.Contains("3-5") || o.Contains("3 a 5") || o.Contains("3 to 5") || o.Contains("2-4") || o.Contains("4+"))



                                           ?? validOptions.FirstOrDefault(o => o.StartsWith("3") || o.StartsWith("2") || o.Contains("3") || o.Contains("2"))



                                           ?? validOptions.FirstOrDefault();



                        }



                    }



                    // 4. Idioma inglês (Regra: SEMPRE Intermediário / Intermediate / Intermedio, NUNCA Native nem Ninguno)



                    else if (selQuestion.Contains("ingles") || selQuestion.Contains("english") || selQuestion.Contains("idioma") || selQuestion.Contains("language"))



                    {



                        selectedOption = validOptions.FirstOrDefault(o => 



                            o.Contains("Intermediário", StringComparison.OrdinalIgnoreCase) || 



                            o.Contains("Intermediate", StringComparison.OrdinalIgnoreCase) || 



                            o.Contains("Intermedio", StringComparison.OrdinalIgnoreCase) || 



                            o.Contains("Intermédio", StringComparison.OrdinalIgnoreCase) ||



                            o.Contains("Conversational", StringComparison.OrdinalIgnoreCase) ||



                            o.Contains("Working", StringComparison.OrdinalIgnoreCase) ||



                            o.Contains("B2", StringComparison.OrdinalIgnoreCase) ||



                            o.Contains("B1", StringComparison.OrdinalIgnoreCase))



                            ?? validOptions.FirstOrDefault(o => !o.Contains("Native", StringComparison.OrdinalIgnoreCase) && !o.Contains("Ninguno", StringComparison.OrdinalIgnoreCase) && !o.Contains("None", StringComparison.OrdinalIgnoreCase));



                    }



                    // 5. Sim / Não



                    else if (validOptions.Any(o => o.Equals("Yes", StringComparison.OrdinalIgnoreCase) || o.Equals("Sim", StringComparison.OrdinalIgnoreCase)))



                    {



                        bool isNoQuestion = selQuestion.Contains("visto") || selQuestion.Contains("patrocinio") || selQuestion.Contains("sponsor") || selQuestion.Contains("visa") || selQuestion.Contains("deficiencia") || selQuestion.Contains("crime") || selQuestion.Contains("kubernetes") || selQuestion.Contains("k8s");



                        selectedOption = isNoQuestion 



                            ? validOptions.FirstOrDefault(o => o.Equals("No", StringComparison.OrdinalIgnoreCase) || o.Equals("Não", StringComparison.OrdinalIgnoreCase) || o.Equals("Nao", StringComparison.OrdinalIgnoreCase))



                            : validOptions.FirstOrDefault(o => o.Equals("Yes", StringComparison.OrdinalIgnoreCase) || o.Equals("Sim", StringComparison.OrdinalIgnoreCase) || o.Equals("Sí", StringComparison.OrdinalIgnoreCase) || o.Equals("Si", StringComparison.OrdinalIgnoreCase));



                    }







                    // 6. DeepSeek para dropdown se disponível



                    if (string.IsNullOrEmpty(selectedOption) && _deepSeekService.IsConfigured)



                    {



                        try



                        {



                            selectedOption = await _deepSeekService.PickSelectOptionAsync(selQuestion, validOptions, job.Title, profile, msg => AddLog(msg), ct);



                        }



                        catch { }



                    }







                    // 7. Fallback seguro



                    if (string.IsNullOrEmpty(selectedOption))



                    {



                        selectedOption = validOptions.FirstOrDefault();



                    }







                    if (!string.IsNullOrEmpty(selectedOption))



                    {



                        await sel.SelectOptionAsync(new[] { selectedOption });



                        AddLog($"   ✔️ [SELEÇÃO DROPDOWN] '{selectedOption}' para '{selQuestion.Substring(0, Math.Min(selQuestion.Length, 35))}'");



                    }



                }



            }



            catch (Exception ex)



            {



                AddLog($"[AVISO DROPDOWN] {ex.Message}");



            }







            // Pausa orgânica de revisão (simula o candidato lendo o formulário antes de clicar em Avançar)



            int reviewDelay = Random.Shared.Next(1100, 2200);



            await Task.Delay(reviewDelay, ct);







            var activeModalNav = await EnsureAndGetEasyApplyModalAsync(page);







            // TRAVA DE SEGURANÇA OBRIGATÓRIA (ANTI-MISMATCH GUARD)



            // Se estivermos em uma etapa de currículo e o currículo ativo não for compatível com a vaga, NÃO AVANÇAR!



            try



            {



                bool isCvStepNow = await page.EvaluateAsync<bool>(@"() => {



                    const modal = document.querySelector('[data-easy-apply-active-modal=""true""]')



                        || document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal')



                        || document.body;



                    const norm = (s) => (s || '').toLowerCase()



                        .replace(/[áàãâ]/g, 'a').replace(/[éê]/g, 'e').replace(/í/g, 'i')



                        .replace(/[óõô]/g, 'o').replace(/ú/g, 'u').replace(/ç/g, 'c')



                        .replace(/[^a-z0-9 ]/g, ' ').replace(/\s+/g, ' ').trim();



                    const txt = norm((modal.innerText || '') + ' ' + (modal.textContent || ''));



                    return txt.includes('curriculo') || txt.includes('resume') || txt.includes('carregar curriculo') || txt.includes('bruno nascimento');



                }");







                if (isCvStepNow)



                {



                    string checkedCvText = await page.EvaluateAsync<string>(@"() => {



                        const modal = document.querySelector('[data-easy-apply-active-modal=""true""]')



                            || document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal')



                            || document.body;



                        const radios = Array.from(modal.querySelectorAll('input[type=""radio""], [role=""radio""]'));



                        for (const r of radios) {



                            if (r.checked || r.getAttribute('aria-checked') === 'true') {



                                const card = r.closest('li, [class*=""document-upload""], [data-test-document-upload-item], fieldset > div') || r.parentElement;



                                return (card ? (card.innerText || '') + ' ' + (card.textContent || '') : '').toLowerCase();



                            }



                        }



                        const checkedCard = modal.querySelector('.jobs-document-upload__item--selected, [aria-checked=""true""], .selected, .checked');



                        if (checkedCard) {



                            return (checkedCard.innerText || checkedCard.textContent || '').toLowerCase();



                        }



                        return '';



                    }");







                    if (!string.IsNullOrWhiteSpace(checkedCvText))



                    {



                        bool targetIsReact = cvFileName.Contains("React", StringComparison.OrdinalIgnoreCase) || detectedStack.Contains("React", StringComparison.OrdinalIgnoreCase);



                        bool targetIsAngular = cvFileName.Contains("Angular", StringComparison.OrdinalIgnoreCase) || detectedStack.Contains("Angular", StringComparison.OrdinalIgnoreCase);



                        bool targetIsEn = cvFileName.Contains("_EN", StringComparison.OrdinalIgnoreCase) || detectedLanguage == "EN";







                        bool hasFatalMismatch = false;



                        string mismatchReason = "";







                        if (targetIsReact && (checkedCvText.Contains("backend") || checkedCvText.Contains("angular")) && !checkedCvText.Contains("react"))



                        {



                            hasFatalMismatch = true;



                            mismatchReason = $"Vaga exige React, mas o currículo selecionado é Backend/Angular";



                        }



                        else if (targetIsAngular && (checkedCvText.Contains("backend") || checkedCvText.Contains("react")) && !checkedCvText.Contains("angular"))



                        {



                            hasFatalMismatch = true;



                            mismatchReason = $"Vaga exige Angular, mas o currículo selecionado é Backend/React";



                        }



                        else if (!targetIsEn && (checkedCvText.Contains("_en") || checkedCvText.Contains("english")) && !checkedCvText.Contains("_react.docx") && !checkedCvText.Contains("_angular.docx") && !checkedCvText.Contains("_backend.docx"))



                        {



                            hasFatalMismatch = true;



                            mismatchReason = $"Vaga nacional PT, mas o currículo selecionado está em Inglês";



                        }



                        else if (targetIsEn && !checkedCvText.Contains("_en") && !checkedCvText.Contains("english") && !checkedCvText.Contains(" en.") && !checkedCvText.Contains(" en ") && !checkedCvText.Contains("(en)"))



                        {



                            hasFatalMismatch = true;



                            mismatchReason = $"Vaga internacional EN, mas o currículo selecionado está em Português";



                        }







                        if (hasFatalMismatch)



                        {



                            AddLog($"🛑 [TRAVA DE SEGURANÇA ATIVADA] {mismatchReason}!");



                            AddLog("⚠️ [BLOQUEIO DE AVANÇO] O robô recusou o avanço para não enviar currículo trocado!");



                            FocusBrowserWindow();



                            



                            AddLog("🔔 [MODO COPILOTO CV] Janela em foco na tela. Ajuste o currículo correto ou avance em até 45s...");



                            bool copilotResolved = false;



                            for (int cSec = 0; cSec < 45; cSec++)



                            {



                                await Task.Delay(1000, ct);



                                string newFingerprint = await GetModalFingerprintAsync(page);



                                if (!newFingerprint.Contains("Currículo") && !newFingerprint.Contains("Resume") && !newFingerprint.Contains("2 de 5"))



                                {



                                    copilotResolved = true;



                                    AddLog("🎉 [COPILOTO CONCLUÍDO] Etapa de currículo superada com sucesso!");



                                    break;



                                }



                            }







                            if (!copilotResolved)



                            {



                                AddLog("⏳ [TIMEOUT COPILOTO] Salvando vaga como 'Requer Revisão' para evitar submissão errônea.");



                                try



                                {



                                    var dismissBtn = GetEasyApplyModal(page).Locator("button[aria-label*='Fechar'], button[aria-label*='Dismiss'], button[data-test-modal-close-btn]").First;



                                    if (await dismissBtn.IsVisibleAsync())



                                    {



                                        await dismissBtn.ClickAsync();



                                        await Task.Delay(1000, ct);



                                        var discardConfirm = page.Locator("button:has-text('Descartar'), button:has-text('Discard')").First;



                                        if (await discardConfirm.IsVisibleAsync()) await discardConfirm.ClickAsync();



                                    }



                                }



                                catch { }







                                await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Requer Revisão", $"Trava de segurança: {mismatchReason}");



                                return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



                            }



                        }



                    }



                }



            }



            catch (Exception ex)



            {



                AddLog($"[AVISO TRAVA CV] {ex.Message}");



            }







            // Rolar todo o modal até o rodapé para renderizar campos lazy e garantir que o rodapé esteja visível



            try



            {



                await page.EvaluateAsync(@"() => {



                    const getModal = () => {



                        const outlet = document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal, [data-test-modal-id=""easy-apply-modal""]');



                        if (outlet) return outlet;



                        const candidates = Array.from(document.querySelectorAll('[role=""dialog""], .artdeco-modal')).filter(d => !d.closest('#msg-overlay, .msg-overlay-list-bubble') && (!d.id || !d.id.includes('msg-overlay')));



                        return candidates[0] || null;



                    };



                    const m = getModal();



                    if (m) {



                        const scroller = m.querySelector('.jobs-easy-apply-modal__content, .artdeco-modal__content, form, div[tabindex=""-1""]') || m;



                        if (scroller) {



                            scroller.scrollTop = scroller.scrollHeight;



                        }



                    }



                }");



                await Task.Delay(400, ct);



            }



            catch { }







            // f) Capturar texto do modal antes de tentar avançar para verificar se houve transição de etapa



            string modalFingerprintBefore = await GetModalFingerprintAsync(page);







            bool clicked = false;



            string btnType = "none";



            string btnText = "";



            bool advanceAttempted = false;







            // 1. TENTATIVA DIRETA PLAYWRIGHT (Dispara eventos nativos reais de mouse)



            try



            {



                // A. Botão Enviar / Finalizar (buscado diretamente dentro do modal ativo)



                var submitBtn = activeModalNav.Locator("button")



                    .Filter(new() { HasTextRegex = new System.Text.RegularExpressions.Regex(@"^(Enviar candidatura|Submit application|Enviar|Submit)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) })



                    .First;







                if (await submitBtn.CountAsync() > 0 && await submitBtn.IsVisibleAsync())



                {



                    bool isSubDisabled = await submitBtn.IsDisabledAsync();



                    string ariaDis = await submitBtn.GetAttributeAsync("aria-disabled") ?? "false";



                    if (isSubDisabled || ariaDis == "true")



                    {



                        AddLog("⚠️ [AVISO] Botão 'Enviar candidatura' está desabilitado no momento (validação pendente no formulário).");



                    }



                    else



                    {



                        btnText = (await submitBtn.InnerTextAsync()).Trim();



                        btnType = "submit";



                        clicked = true;



                        AddLog($"🚀 [SUBMISSÃO] Botão '{btnText}' localizado via Playwright! Clicando...");



                        await submitBtn.ScrollIntoViewIfNeededAsync();



                        await submitBtn.ClickAsync(new() { Timeout = 4000 });



                    }



                }







                // B. Botão Revisar



                if (!clicked)



                {



                    var reviewBtn = activeModalNav.Locator("button")



                        .Filter(new() { HasTextRegex = new System.Text.RegularExpressions.Regex(@"^(Revisar|Review|Avaliar|Evaluar)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) })



                        .First;







                    if (await reviewBtn.CountAsync() > 0 && await reviewBtn.IsVisibleAsync())



                    {



                        btnText = (await reviewBtn.InnerTextAsync()).Trim();



                        btnType = "review";



                        clicked = true;



                        AddLog($"➡️ [REVISÃO/AVALIAR] Botão '{btnText}' localizado via Playwright! Clicando...");



                        await reviewBtn.ScrollIntoViewIfNeededAsync();



                        await reviewBtn.ClickAsync(new() { Timeout = 4000 });



                        advanceAttempted = true;



                    }



                }







                // C. Botão Avançar / Next (Botão Primário no Rodapé)



                if (!clicked)



                {



                    var nextBtn = activeModalNav.Locator(".artdeco-modal__actionbar button.artdeco-button--primary, footer button.artdeco-button--primary, button[data-easy-apply-next-button], button.artdeco-button--primary")



                        .Filter(new() { HasNotText = "Candidatura simplificada" })



                        .Filter(new() { HasNotText = "Salvar" })



                        .Filter(new() { HasNotText = "Seguir" })



                        .Filter(new() { HasNotText = "Comece já" })



                        .Filter(new() { HasNotText = "Começar" })



                        .Filter(new() { HasNotText = "Assinar" })



                        .Filter(new() { HasNotText = "Experimente" })



                        .Filter(new() { HasNotText = "Remover" })



                        .First;







                    if (await nextBtn.CountAsync() > 0 && await nextBtn.IsVisibleAsync())



                    {



                        btnText = (await nextBtn.InnerTextAsync()).Trim();



                        btnType = "next";



                        clicked = true;



                        AddLog($"➡️ [AVANÇAR] Botão '{btnText}' localizado via Playwright! Clicando...");



                        await nextBtn.ScrollIntoViewIfNeededAsync();



                        await nextBtn.ClickAsync(new() { Timeout = 4000 });



                        advanceAttempted = true;



                    }



                }



            }



            catch (Exception ex)



            {



                AddLog($"[AVISO CLIQUE PLAYWRIGHT] {ex.Message}");



            }







            // 2. FALLBACK VIA JAVASCRIPT EVALUATION SE O PLAYWRIGHT NÃO TIVER CLICADO



            if (!clicked)



            {



                var btnResult = await page.EvaluateAsync<JsonElement>(@"() => {



                    const getModal = () => {



                        const outlet = document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal, [data-test-modal-id=""easy-apply-modal""]');



                        if (outlet) return outlet;



                        const candidates = Array.from(document.querySelectorAll('[role=""dialog""], .artdeco-modal')).filter(d => !d.closest('#msg-overlay, .msg-overlay-list-bubble') && (!d.id || !d.id.includes('msg-overlay')));



                        for (const c of candidates) {



                            if (c.querySelector('.jobs-easy-apply-content, form, .artdeco-modal__actionbar, footer, .jobs-document-upload')) return c;



                            const txt = (c.innerText || '').toLowerCase();



                            if (txt.includes('candidate-se') || txt.includes('apply')) return c;



                        }



                        return candidates[0] || document.body;



                    };







                    const modal = getModal();



                    if (!modal) {



                        return { clicked: false, type: 'none', text: '', visibleButtons: [] };



                    }







                    const buttons = Array.from(modal.querySelectorAll('button')).filter(b => {



                        if (b.closest('#msg-overlay, .msg-overlay-list-bubble')) return false;



                        const style = window.getComputedStyle(b);



                        return style.display !== 'none' && style.visibility !== 'hidden';



                    });







                    const btnTexts = buttons.map(b => (b.innerText || '').trim()).filter(Boolean);







                    // 1. Submit



                    const submitBtn = buttons.find(b => {



                        const t = (b.innerText || '').toLowerCase().trim();



                        const isSub = t.includes('enviar candidatura') || t.includes('submit application') || t === 'enviar' || t === 'submit';



                        return isSub && !t.includes('candidatura simplificada');



                    });



                    if (submitBtn) {



                        const isDis = submitBtn.disabled || submitBtn.getAttribute('aria-disabled') === 'true' || submitBtn.classList.contains('artdeco-button--disabled');



                        if (isDis) {



                            return { clicked: false, type: 'submit_disabled', text: (submitBtn.innerText || '').trim(), visibleButtons: btnTexts };



                        }



                        submitBtn.scrollIntoView({ behavior: 'instant', block: 'center' });



                        submitBtn.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window }));



                        submitBtn.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window }));



                        submitBtn.click();



                        return { clicked: true, type: 'submit', text: (submitBtn.innerText || '').trim(), visibleButtons: btnTexts };



                    }







                    // 2. Review



                    const reviewBtn = buttons.find(b => {



                        const t = (b.innerText || '').toLowerCase().trim();



                        return t.includes('revisar') || t.includes('review') || t.includes('avaliar');



                    });



                    if (reviewBtn) {



                        reviewBtn.scrollIntoView({ behavior: 'instant', block: 'center' });



                        reviewBtn.click();



                        return { clicked: true, type: 'review', text: (reviewBtn.innerText || '').trim(), visibleButtons: btnTexts };



                    }







                    // 3. Next / Primary



                    const nextBtn = buttons.find(b => {



                        const t = (b.innerText || '').toLowerCase().trim();



                        const isPrimary = b.classList.contains('artdeco-button--primary') || b.getAttribute('data-easy-apply-next-button') !== null;



                        const isForbidden = t.includes('candidatura simplificada') || t.includes('easy apply') || t.includes('salvar') || t.includes('save') || t.includes('seguir') || t.includes('follow') || t.includes('descartar') || t.includes('cancelar') || t.includes('dismiss');



                        return !isForbidden && (t.includes('avançar') || t.includes('next') || t.includes('continuar') || t.includes('siguiente') || isPrimary);



                    });



                    if (nextBtn) {



                        nextBtn.scrollIntoView({ behavior: 'instant', block: 'center' });



                        nextBtn.click();



                        return { clicked: true, type: 'next', text: (nextBtn.innerText || '').trim(), visibleButtons: btnTexts };



                    }







                    return { clicked: false, type: 'none', text: '', visibleButtons: btnTexts };



                }");







                var visibleList = new List<string>();



                if (btnResult.TryGetProperty("visibleButtons", out var vb) && vb.ValueKind == JsonValueKind.Array)



                {



                    foreach (var b in vb.EnumerateArray())



                    {



                        string t = b.GetString() ?? "";



                        if (!string.IsNullOrWhiteSpace(t)) visibleList.Add(t);



                    }



                }



                if (visibleList.Any())



                {



                    AddLog($"🔍 [BOTÕES NO MODAL] {string.Join(" | ", visibleList)}");



                }







                clicked = btnResult.TryGetProperty("clicked", out var cVal) && cVal.GetBoolean();



                btnType = btnResult.TryGetProperty("type", out var tVal) ? tVal.GetString() ?? "" : "";



                btnText = btnResult.TryGetProperty("text", out var txVal) ? txVal.GetString() ?? "" : "";







                if (btnType == "submit_disabled")



                {



                    AddLog("⚠️ [AVISO] Botão 'Enviar candidatura' está desabilitado no LinkedIn. Existem campos obrigatórios ou validações pendentes na página.");



                }



                else if (clicked)



                {



                    AddLog($"➡️ [{(btnType == "review" ? "REVISÃO/AVALIAR" : (btnType == "submit" ? "SUBMISSÃO" : "AVANÇAR"))}] Clicado no botão '{btnText}' via JavaScript...");



                    advanceAttempted = (btnType != "submit");



                }



            }







            if (clicked && btnType == "submit")



            {



                AddLog($"🚀 [SUBMISSÃO] Botão '{btnText}' acionado! Aguardando confirmação REAL do LinkedIn...");







                // Aguarda 2 segundos iniciais para o LinkedIn disparar a requisição de rede



                await Task.Delay(2000, ct);







                bool confirmed = false;



                string confirmationReason = "";







                for (int waitSec = 1; waitSec <= 15; waitSec++)



                {



                    await Task.Delay(1000, ct);







                    // 1. Verificar se a tela/modal de confirmação oficial pós-candidatura surgiu



                    bool hasPostApplyModal = false;



                    try



                    {



                        hasPostApplyModal = await page.EvaluateAsync<bool>(@"() => {



                            const norm = (s) => (s || '').toLowerCase()



                                .replace(/[áàãâ]/g, 'a').replace(/[éê]/g, 'e').replace(/í/g, 'i')



                                .replace(/[óõô]/g, 'o').replace(/ú/g, 'u').replace(/ç/g, 'c')



                                .replace(/[^a-z0-9 ]/g, ' ').replace(/\s+/g, ' ').trim();



                            



                            const bodyText = norm(document.body.innerText || '');



                            if (bodyText.includes('candidatura enviada') ||



                                bodyText.includes('sua candidatura foi enviada') ||



                                bodyText.includes('your application was sent') ||



                                bodyText.includes('application submitted') ||



                                bodyText.includes('application sent') ||



                                bodyText.includes('status da candidatura') ||



                                bodyText.includes('ver curriculo') ||



                                bodyText.includes('view resume')) {



                                return true;



                            }







                            const postApply = document.querySelector('.jobs-post-apply-modal, [data-test-modal-id=""post-apply-modal""]');



                            if (postApply && window.getComputedStyle(postApply).display !== 'none') {



                                return true;



                            }







                            return false;



                        }");



                    }



                    catch { }







                    if (hasPostApplyModal)



                    {



                        confirmed = true;



                        confirmationReason = "Tela/Status oficial 'Candidatura enviada' detectada no LinkedIn!";



                        AddLog($"🎉 [CONFIRMAÇÃO LINKEDIN] {confirmationReason}");







                        // Se houver botão específico 'Concluído' ou 'Done', clica nele para fechar o diálogo



                        try



                        {



                            var doneBtn = page.Locator("button:has-text('Concluído'), button:has-text('Done')").First;



                            if (await doneBtn.IsVisibleAsync())



                            {



                                await doneBtn.ClickAsync();



                                AddLog("✔️ [TELA DE SUCESSO] Botão 'Concluído' clicado para finalizar.");



                            }



                        }



                        catch { }



                        break;



                    }







                    // 2. Verificar se na página da vaga o botão/status virou 'Candidatou-se', 'Applied' ou 'Candidatura enviada'



                    bool isAppliedOnPage = false;



                    try



                    {



                        isAppliedOnPage = await page.EvaluateAsync<bool>(@"() => {



                            const norm = (s) => (s || '').toLowerCase()



                                .replace(/[áàãâ]/g, 'a').replace(/[éê]/g, 'e').replace(/í/g, 'i')



                                .replace(/[óõô]/g, 'o').replace(/ú/g, 'u').replace(/ç/g, 'c')



                                .replace(/[^a-z0-9 ]/g, ' ').replace(/\s+/g, ' ').trim();







                            const applySection = document.querySelector('.jobs-s-apply, .jobs-apply-button--top-card, .jobs-unified-top-card, .jobs-details__main-content');



                            if (applySection) {



                                const sTxt = norm(applySection.innerText || '');



                                if (sTxt.includes('candidatura enviada') || sTxt.includes('candidatou se') || sTxt.includes('applied') || sTxt.includes('status da candidatura')) {



                                    return true;



                                }



                            }







                            const candidateButtons = Array.from(document.querySelectorAll('.jobs-s-apply button, .jobs-apply-button, button'));



                            return candidateButtons.some(b => {



                                const t = norm(b.innerText || '');



                                return t === 'candidatou se' || t === 'applied' || t.includes('candidatou se') || t.includes('candidatura enviada');



                            });



                        }");



                    }



                    catch { }







                    if (isAppliedOnPage)



                    {



                        confirmed = true;



                        confirmationReason = "Status na página da vaga atualizado para 'Candidatura enviada' / 'Candidatou-se'!";



                        AddLog($"🎉 [CONFIRMAÇÃO LINKEDIN] {confirmationReason}");



                        break;



                    }



                }







                if (confirmed)



                {



                    try



                    {



                        await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "submission_confirmed_success.png") });



                    }



                    catch { }







                    // Fecha qualquer modal restante pós-confirmação para desobstruir a tela



                    try



                    {



                        var closeRemains = page.Locator("button[aria-label*='Fechar']:visible, button[aria-label*='Dismiss']:visible, button:has-text('Concluído'):visible").First;



                        if (await closeRemains.IsVisibleAsync()) await closeRemains.ClickAsync();



                    }



                    catch { }







                    AddLog($"✅ [SUBMISSÃO CONFIRMADA] Candidatura concluída com sucesso no LinkedIn!");



                    return new EasyApplyResult(true, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



                }



                else



                {



                    AddLog("⚠️ [SUBMISSÃO NÃO CONFIRMADA] O robô acionou 'Enviar candidatura', mas o LinkedIn não confirmou o envio (não houve tela de sucesso nem status 'Candidatou-se').");



                    try



                    {



                        await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "submission_failed_debug.png") });



                        AddLog("📸 [DEBUG] Screenshot do estado final salvo em /submission_failed_debug.png");



                    }



                    catch { }







                    await RecordAuditAsync(job.Title, job.Company, job.Location, job.Url, "Requer Revisão", "Submissão acionada, mas LinkedIn não retornou confirmação de candidatura.");



                    return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



                }



            }







            // Checar se avançou de fato monitorando transição por até 6 segundos (12 x 500ms)



            bool advanced = false;



            string lastCheckedFingerprint = "";



            for (int waitCount = 0; waitCount < 12; waitCount++)



            {



                await Task.Delay(500, ct);



                lastCheckedFingerprint = await GetModalFingerprintAsync(page);







                if (!string.IsNullOrEmpty(lastCheckedFingerprint) && !lastCheckedFingerprint.StartsWith("error:") && lastCheckedFingerprint != modalFingerprintBefore)



                {



                    advanced = true;



                    AddLog($"🎉 [TRANSIÇÃO DETECTADA] Nova etapa identificada: '{lastCheckedFingerprint}'");



                    break;



                }



            }







            if (!advanced)



            {



                AddLog($"ℹ️ [STATUS TRANSIÇÃO] Antes: '{modalFingerprintBefore}' | Atual: '{lastCheckedFingerprint}'");



            }







            // Tirar screenshot imediato pós-clique para diagnóstico



            try



            {



                await page.ScreenshotAsync(new() { Path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", $"step_{step}_after_click.png") });



            }



            catch { }







            // Checar se o LinkedIn exibiu erros de validação inline



            try



            {



                var inlineErrors = await activeModalNav.Locator("p.artdeco-inline-feedback--error:visible, span.artdeco-inline-feedback__message:visible, .fb-form-element--error:visible").AllInnerTextsAsync();



                var cleanErrors = inlineErrors.Select(e => e.Trim()).Where(e => !string.IsNullOrEmpty(e)).Distinct().ToList();



                if (cleanErrors.Any())



                {



                    AddLog($"🚨 [VALIDAÇÃO DO LINKEDIN] Campo com aviso: {string.Join(" | ", cleanErrors)}");



                }



            }



            catch { }







            if (advanceAttempted && advanced)



            {



                AddLog($"✅ [ETAPA {step}] Concluída com sucesso! Avançando para a próxima etapa...");



                continue;



            }







            // =========================================================================



            // 🧠 CAMADA 1.5: DEEPSEEK AUTO-HEALING / AUTO-CORREÇÃO EM TEMPO REAL



            // =========================================================================



            if (_deepSeekService.IsConfigured)



            {



                AddLog("🤖 [DEEPSEEK AUTO-HEALING] Analisando o modal e erros na tela para auto-correção...");



                try



                {



                    var modalSnapshot = await page.EvaluateAsync<string>(@"() => {



                        const getModal = () => {



                            const outlet = document.querySelector('#artdeco-modal-outlet [role=""dialog""], #artdeco-modal-outlet .artdeco-modal, .jobs-easy-apply-modal, [data-test-modal-id=""easy-apply-modal""]');



                            if (outlet) return outlet;



                            const candidates = Array.from(document.querySelectorAll('[role=""dialog""], .artdeco-modal')).filter(d => !d.closest('#msg-overlay, .msg-overlay-list-bubble') && (!d.id || !d.id.includes('msg-overlay')));



                            for (const c of candidates) {



                                if (c.querySelector('.jobs-easy-apply-content, form, .artdeco-modal__actionbar, footer, .jobs-document-upload')) return c;



                                const txt = (c.innerText || '').toLowerCase();



                                if (txt.includes('candidate-se') || txt.includes('apply')) return c;



                            }



                            return candidates[0] || document.body;



                        };



                        const modal = getModal();







                        const errors = Array.from(modal.querySelectorAll('.artdeco-inline-feedback--error, .fb-form-element--error, [role=""alert""]')).map(e => e.innerText.trim()).filter(Boolean);



                        const fields = Array.from(modal.querySelectorAll('input, select, textarea, button')).map((el, idx) => {



                            el.setAttribute('data-ea-idx', String(idx));



                            let label = '';



                            if (el.id) {



                                try { const l = document.querySelector(`label[for='${CSS.escape(el.id)}']`); if (l) label = l.innerText; } catch(e){}



                            }



                            const parentLabel = el.closest('label');



                            if (parentLabel) label += ' ' + parentLabel.innerText;



                            const container = el.closest('.jobs-easy-apply-form-section__grouping, .fb-dash-form-element, fieldset');



                            if (container) label += ' ' + container.innerText;







                            return {



                                idx: idx,



                                tag: el.tagName.toLowerCase(),



                                type: el.type || '',



                                id: el.id || '',



                                name: el.name || '',



                                value: el.value || '',



                                label: label.trim().substring(0, 100),



                                text: el.innerText ? el.innerText.trim().substring(0, 60) : '',



                                isRequired: el.hasAttribute('required') || el.getAttribute('aria-required') === 'true',



                                isChecked: el.checked,



                                disabled: el.disabled,



                                options: el.tagName.toLowerCase() === 'select' ? Array.from(el.options).map(o => (o.text || '').trim()).filter(Boolean) : []



                            };



                        });



                        return JSON.stringify({ errors, fields: fields.filter(f => f.type !== 'hidden'), textSnippet: modal.innerText.substring(0, 1500) });



                    }");







                    var actions = await _deepSeekService.DiagnoseAndSolveModalAsync(modalSnapshot, job.Title, profile, msg => AddLog(msg), ct);



                    if (actions != null && actions.Any())



                    {



                        AddLog($"🧠 [DEEPSEEK AUTO-HEALING] {actions.Count} ação(ões) corretiva(s) identificada(s) pela IA:");







                        JobDiagnostic? currentDiag = null;



                        try



                        {



                            using var diagScope = _serviceProvider.CreateScope();



                            var diagDb = diagScope.ServiceProvider.GetRequiredService<JobHunterDbContext>();



                            currentDiag = new JobDiagnostic



                            {



                                JobTitle = job.Title,



                                Company = job.Company,



                                StepNumber = step,



                                IssueDetected = $"Formulário com validação pendente na Etapa {step}",



                                AiDiagnosis = $"{actions.Count} ação(ões) gerada(s): {actions.FirstOrDefault()?.Reason}",



                                AiActionsExecuted = JsonSerializer.Serialize(actions),



                                Resolved = false,



                                CreatedAt = DateTime.UtcNow



                            };



                            diagDb.JobDiagnostics.Add(currentDiag);



                            await diagDb.SaveChangesAsync(ct);



                        }



                        catch { }







                        foreach (var act in actions)



                        {



                            string rawSelector = act.Selector ?? "";



                            string cleanSelector = rawSelector.Replace("«", "").Replace("»", "").Replace("“", "").Replace("”", "").Replace("\"", "").Replace("'", "").Trim();



                            string rawId = cleanSelector.StartsWith("#") ? cleanSelector.Substring(1) : (cleanSelector.StartsWith("[id=") ? cleanSelector.Replace("[id=", "").Replace("]", "") : cleanSelector);







                            string safeSelector = act.Idx.HasValue ? $"[data-ea-idx='{act.Idx.Value}']" : (!string.IsNullOrEmpty(rawId) ? $"[id='{rawId}']" : cleanSelector);







                            AddLog($"   👉 [{act.Action.ToUpper()}] {act.Reason} (Seletor: '{safeSelector}')");



                            try



                            {



                                if (act.Action == "fill")



                                {



                                    var targetInput = (act.Idx.HasValue ? page.Locator($"[data-ea-idx='{act.Idx.Value}']") : page.Locator($"[id='{rawId}'], {cleanSelector}")).First;



                                    bool found = false;



                                    try { found = await targetInput.CountAsync() > 0 && await targetInput.IsVisibleAsync(); } catch { }



                                    if (found)



                                    {



                                        await targetInput.ScrollIntoViewIfNeededAsync();



                                        await targetInput.ClickAsync(new() { Timeout = 2000 });



                                        await targetInput.FillAsync(act.Value, new() { Timeout = 3000 });



                                        await targetInput.DispatchEventAsync("input");



                                        await targetInput.DispatchEventAsync("change");



                                        await targetInput.DispatchEventAsync("blur");



                                    }



                                    else



                                    {



                                        await page.EvaluateAsync(@"([idx, id, sel, val]) => {



                                            try {



                                                let el = null;



                                                if (idx !== null && idx !== undefined) el = document.querySelector(`[data-ea-idx='${idx}']`);



                                                if (!el && id) el = document.getElementById(id) || document.querySelector(`[id='${id}']`);



                                                if (!el && sel) el = document.querySelector(sel);



                                                if (el) {



                                                    const proto = (el.tagName === 'TEXTAREA' || el.tagName?.toLowerCase() === 'textarea')



                                                        ? window.HTMLTextAreaElement.prototype



                                                        : window.HTMLInputElement.prototype;



                                                    const nativeSetter = Object.getOwnPropertyDescriptor(proto, 'value')?.set;



                                                    if (nativeSetter) nativeSetter.call(el, val);



                                                    else el.value = val;



                                                    el.dispatchEvent(new Event('input', { bubbles: true }));



                                                    el.dispatchEvent(new Event('change', { bubbles: true }));



                                                    el.dispatchEvent(new Event('blur', { bubbles: true }));



                                                }



                                            } catch(e) {}



                                        }", new object?[] { act.Idx, rawId, cleanSelector, act.Value });



                                    }



                                }



                                else if (act.Action == "click")



                                {



                                    var targetBtn = (act.Idx.HasValue ? page.Locator($"[data-ea-idx='{act.Idx.Value}']") : page.Locator($"[id='{rawId}'], {cleanSelector}")).First;



                                    bool found = false;



                                    try { found = await targetBtn.CountAsync() > 0 && await targetBtn.IsVisibleAsync(); } catch { }



                                    if (found)



                                    {



                                        await targetBtn.ScrollIntoViewIfNeededAsync();



                                        try



                                        {



                                            await targetBtn.ClickAsync(new() { Timeout = 3000 });



                                        }



                                        catch



                                        {



                                            await targetBtn.ClickAsync(new() { Force = true, Timeout = 3000 });



                                        }



                                    }



                                    else



                                    {



                                        await page.EvaluateAsync(@"([idx, id, sel]) => {



                                            try {



                                                let el = null;



                                                if (idx !== null && idx !== undefined) el = document.querySelector(`[data-ea-idx='${idx}']`);



                                                if (!el && id) el = document.getElementById(id) || document.querySelector(`[id='${id}']`);



                                                if (!el && sel) el = document.querySelector(sel);



                                                if (el) {



                                                    el.click();



                                                    if (el.tagName.toLowerCase() === 'input' && (el.type === 'radio' || el.type === 'checkbox')) {



                                                        el.checked = true;



                                                        el.dispatchEvent(new Event('input', { bubbles: true }));



                                                        el.dispatchEvent(new Event('change', { bubbles: true }));



                                                    }



                                                    const lbl = document.querySelector(`label[for='${CSS.escape(el.id)}']`) || el.closest('label');



                                                    if (lbl) lbl.click();



                                                }



                                            } catch(e) {}



                                        }", new object?[] { act.Idx, rawId, cleanSelector });



                                    }



                                }



                                else if (act.Action == "select")



                                {



                                    var targetSelect = (act.Idx.HasValue ? page.Locator($"[data-ea-idx='{act.Idx.Value}']") : page.Locator($"[id='{rawId}'], {cleanSelector}")).First;



                                    bool found = false;



                                    try { found = await targetSelect.CountAsync() > 0 && await targetSelect.IsVisibleAsync(); } catch { }



                                    if (found)



                                    {



                                        try



                                        {



                                            await targetSelect.SelectOptionAsync(new[] { act.Value }, new() { Timeout = 3000 });



                                        }



                                        catch



                                        {



                                            try



                                            {



                                                await targetSelect.SelectOptionAsync(new SelectOptionValue { Label = act.Value }, new() { Timeout = 3000 });



                                            }



                                            catch { }



                                        }



                                    }



                                    else



                                    {



                                        await page.EvaluateAsync(@"([idx, id, sel, val]) => {



                                            try {



                                                let el = null;



                                                if (idx !== null && idx !== undefined) el = document.querySelector(`[data-ea-idx='${idx}']`);



                                                if (!el && id) el = document.getElementById(id) || document.querySelector(`[id='${id}']`);



                                                if (!el && sel) el = document.querySelector(sel);



                                                if (el && el.tagName.toLowerCase() === 'select') {



                                                    const opt = Array.from(el.options).find(o => o.text.toLowerCase().includes(val.toLowerCase()) || o.value.toLowerCase().includes(val.toLowerCase()));



                                                    if (opt) {



                                                        el.value = opt.value;



                                                        el.dispatchEvent(new Event('change', { bubbles: true }));



                                                        el.dispatchEvent(new Event('input', { bubbles: true }));



                                                    }



                                                }



                                            } catch(e) {}



                                        }", new object?[] { act.Idx, rawId, cleanSelector, act.Value });



                                    }



                                }



                            }



                            catch (Exception ex)



                            {



                                AddLog($"   ⚠️ Falha ao aplicar ação '{act.Action}': {ex.Message}");



                            }



                        }







                        await Task.Delay(1500, ct);







                        // Tentar re-clicar no botão principal de avançar do modal



                        AddLog("🚀 [DEEPSEEK AUTO-HEALING] Re-tentando avançar após aplicar correções...");



                        var retryNext = page.Locator("#artdeco-modal-outlet button.artdeco-button--primary, [role='dialog'] button.artdeco-button--primary, button:has-text('Avançar'), button:has-text('Next'), button:has-text('Siguiente'), button:has-text('Avaliar'), button:has-text('Revisar'), button:has-text('Review'), button:has-text('Evaluar'), button:has-text('Enviar candidatura'), button:has-text('Submit application')")



                            .Filter(new() { HasNot = page.Locator("#msg-overlay, .msg-overlay-list-bubble") })



                            .First;



                        try



                        {



                            if (await retryNext.CountAsync() > 0 && await retryNext.IsVisibleAsync())



                            {



                                await retryNext.ClickAsync(new() { Timeout = 3000 });



                            }



                            else



                            {



                                await page.EvaluateAsync(@"() => {



                                    const btn = document.querySelector('#artdeco-modal-outlet button.artdeco-button--primary, .jobs-easy-apply-modal button.artdeco-button--primary, div[role=""dialog""] button.artdeco-button--primary')



                                             || Array.from(document.querySelectorAll('button')).find(b => {



                                                 const t = (b.innerText || '').toLowerCase().trim();



                                                 return (t.includes('avançar') || t.includes('next') || t.includes('siguiente') || t.includes('avaliar') || t.includes('revisar') || t.includes('review') || t.includes('evaluar') || t.includes('enviar candidatura') || t.includes('submit')) && !b.closest('#msg-overlay');



                                             });



                                    if (btn) btn.click();



                                }");



                            }



                        }



                        catch { }







                        // Verificar se agora avançou



                        for (int waitCount = 0; waitCount < 10; waitCount++)



                        {



                            await Task.Delay(500, ct);



                            string afterFixFingerprint = await GetModalFingerprintAsync(page);



                            if (!string.IsNullOrEmpty(afterFixFingerprint) && !afterFixFingerprint.StartsWith("error:") && afterFixFingerprint != modalFingerprintBefore)



                            {



                                AddLog($"🎉 [AUTO-RESOLVIDO COM SUCESSO] A IA do DeepSeek destravou o formulário e avançou de etapa! ('{afterFixFingerprint}')");



                                advanced = true;



                                if (currentDiag != null)



                                {



                                    try



                                    {



                                        using var diagScope = _serviceProvider.CreateScope();



                                        var diagDb = diagScope.ServiceProvider.GetRequiredService<JobHunterDbContext>();



                                        var savedDiag = await diagDb.JobDiagnostics.FindAsync(currentDiag.Id);



                                        if (savedDiag != null)



                                        {



                                            savedDiag.Resolved = true;



                                            await diagDb.SaveChangesAsync(ct);



                                        }



                                    }



                                    catch { }



                                }



                                break;



                            }



                        }







                        if (advanced)



                        {



                            continue;



                        }



                    }



                }



                catch (Exception ex)



                {



                    AddLog($"[AVISO AUTO-HEALING] {ex.Message}");



                }



            }







            // g) MODO COPILOTO HÍBRIDO (CAMADA 2): Pausa de até 60s monitorando intervenção manual



            FocusBrowserWindow();



            try { if (OperatingSystem.IsWindows()) Console.Beep(900, 250); } catch { }



            AddLog("🔔 [MODO COPILOTO] Formulário com validação pendente ou tela atípica.");



            AddLog("🖥️ [JANELA EM FOCO] A janela do Chromium foi maximizada e trazida automaticamente para a frente da sua tela!");



            AddLog("👉 Você pode assumir a janela na sua tela nos próximos 60s. O robô monitora a cada 2s e continuará sozinho assim que avançar!");







            var copilotStart = DateTime.UtcNow;



            bool copilotAdvanced = false;







            while ((DateTime.UtcNow - copilotStart).TotalSeconds < 60)



            {



                ct.ThrowIfCancellationRequested();



                await Task.Delay(2000, ct);







                // 1. Checar se a candidatura já foi enviada com sucesso (toast de confirmação, modal de "Concluído" ou texto na página)



                bool wasSubmitted = false;



                try



                {



                    var successBanner = page.Locator(".artdeco-inline-feedback--success, div[role='alert']:has-text('enviada'), div:has-text('Sua candidatura foi enviada'), div:has-text('Your application was sent'), div:has-text('Candidatura enviada')").First;



                    if (await successBanner.CountAsync() > 0 && await successBanner.IsVisibleAsync())



                    {



                        wasSubmitted = true;



                    }







                    if (!wasSubmitted)



                    {



                        var postDoneBtn = page.Locator("button:has-text('Concluído'), button:has-text('Done')").First;



                        if (await postDoneBtn.CountAsync() > 0 && await postDoneBtn.IsVisibleAsync())



                        {



                            wasSubmitted = true;



                            try { await postDoneBtn.ClickAsync(); } catch { }



                        }



                    }







                    if (!wasSubmitted)



                    {



                        string bodyTxt = await page.InnerTextAsync("body");



                        if (bodyTxt.Contains("Sua candidatura foi enviada") || bodyTxt.Contains("Your application was sent") || bodyTxt.Contains("Candidatura enviada para") || bodyTxt.Contains("Candidatou-se"))



                        {



                            wasSubmitted = true;



                        }



                    }



                }



                catch { }







                if (wasSubmitted)



                {



                    AddLog("🎉 [CANDIDATURA CONFIRMADA] O LinkedIn confirmou o envio da candidatura!");



                    return new EasyApplyResult(true, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



                }







                // 2. Checar se apareceu botão de envio



                var copilotModal = GetEasyApplyModal(page);



                var submitBtn = copilotModal.Locator("footer button:has-text('Enviar candidatura'), footer button:has-text('Submit application'), footer button:has-text('Enviar'), button:has-text('Enviar candidatura'), button:has-text('Submit application')").First;



                bool subVisible = false;



                try { subVisible = await submitBtn.IsVisibleAsync(); } catch { }



                if (subVisible)



                {



                    bool isDis = false;



                    try { isDis = await submitBtn.IsDisabledAsync(); } catch { }



                    string ariaDis = "";



                    try { ariaDis = await submitBtn.GetAttributeAsync("aria-disabled") ?? "false"; } catch { }



                    if (!isDis && ariaDis != "true")



                    {



                        AddLog("🚀 [COPILOTO] Botão de envio habilitado detectado! Submetendo...");



                        await submitBtn.ClickAsync();



                        await Task.Delay(2500, ct);



                    }



                }







                // 3. Checar se o conteúdo da tela mudou



                string liveContent = await GetModalFingerprintAsync(page);



                if (!string.IsNullOrEmpty(liveContent) && liveContent != modalFingerprintBefore)



                {



                    AddLog("🎮 [INTERVENÇÃO CONFIRMADA] Tela avançada com sucesso! Robô reassumindo automação...");



                    copilotAdvanced = true;



                    break;



                }



            }







            if (copilotAdvanced)



            {



                continue;



            }







            // Checagem final de segurança: a vaga por acaso foi enviada?



            try



            {



                string finalCheck = await page.InnerTextAsync("body");



                if (finalCheck.Contains("Sua candidatura foi enviada") || finalCheck.Contains("Your application was sent") || finalCheck.Contains("Candidatura enviada") || finalCheck.Contains("Candidatou-se"))



                {



                    AddLog("🎉 [CANDIDATURA CONFIRMADA NO TIMEOUT] Confirmação de envio detectada no encerramento!");



                    return new EasyApplyResult(true, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



                }



            }



            catch { }







            // CAMADA 3: Timeout esgotado - Salvar para revisão com Deep Link e seguir a fila



            AddLog("⏳ [TIMEOUT COPILOTO (60s)] Salvando vaga para revisão com Deep Link no banco...");



            AddLog("⏭️ Fechando modal e seguindo para a próxima vaga da fila sem travar seu lote.");







            try



            {



                using var diagScope = _serviceProvider.CreateScope();



                var diagDb = diagScope.ServiceProvider.GetRequiredService<JobHunterDbContext>();



                diagDb.JobDiagnostics.Add(new JobDiagnostic



                {



                    JobTitle = job.Title,



                    Company = job.Company,



                    StepNumber = step,



                    IssueDetected = $"Timeout Copiloto (60s) na Etapa {step}",



                    AiDiagnosis = "Formulário continha perguntas específicas ou bloqueios não resolvidos automaticamente.",



                    AiActionsExecuted = null,



                    Resolved = false,



                    CreatedAt = DateTime.UtcNow



                });



                await diagDb.SaveChangesAsync(ct);



            }



            catch { }







            try



            {



                var dismissBtn = GetEasyApplyModal(page).Locator("button[aria-label*='Fechar'], button[aria-label*='Dismiss'], button[data-test-modal-close-btn]").First;



                if (await dismissBtn.IsVisibleAsync())



                {



                    await dismissBtn.ClickAsync();



                    await Task.Delay(1000, ct);



                    var discardConfirm = page.Locator("button:has-text('Descartar'), button:has-text('Discard')").First;



                    if (await discardConfirm.IsVisibleAsync()) await discardConfirm.ClickAsync();



                }



            }



            catch { }







            return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



        }







        return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLanguage, liveAnalysis.EnScore, liveAnalysis.PtScore);



    }







    private async Task<List<ScrapedJob>> ScrapeLinkedInLiveAsync(IPage page, HuntOptions options, CancellationToken ct)



    {



        bool isCustomUrl = !string.IsNullOrWhiteSpace(options.CustomSearchUrl);



        string searchKeyword = "";



        bool isSuperQuery = !string.IsNullOrWhiteSpace(options.CustomQuery);







        if (isCustomUrl)



        {



            AddLog($"🎯 [LINK SALVO / SUGESTÃO LINKEDIN] Navegando diretamente para a URL personalizada:");



            AddLog($"   👉 {options.CustomSearchUrl!.Trim()}");



        }



        else if (isSuperQuery)



        {



            searchKeyword = options.CustomQuery!.Trim();



            AddLog($"⚡ [SUPER FILTRO ATIVADO] Utilizando Query Booleana personalizada no LinkedIn:");



            AddLog($"   👉 {searchKeyword}");



        }



        else if (options.Scope == "International")



        {



            searchKeyword = options.TargetStack switch



            {



                "React" => ".NET React Developer",



                "Angular" => ".NET Angular Developer",



                "Backend" => ".NET Backend Developer",



                _ => ".NET Developer"



            };



        }



        else



        {



            searchKeyword = options.TargetStack switch



            {



                "React" => "desenvolvedor .NET React",



                "Angular" => "desenvolvedor .NET Angular",



                "Backend" => "desenvolvedor .NET Backend",



                _ => "desenvolvedor .NET"



            };



        }







        string dateParam = options.DatePosted switch



        {



            "past24h" => "&f_TPR=r86400",



            "pastWeek" => "&f_TPR=r604800",



            "pastMonth" => "&f_TPR=r2592000",



            _ => ""



        };







        // Nível de experiência: f_E=2 (Assistente/Inicial), f_E=3 (Júnior), f_E=4 (Pleno-sênior).



        // No LinkedIn, Pleno está agrupado no 4. O filtro anti-sênior em C# (IsSeniorOrIntern) descarta qualquer vaga de sênior/lead com 100% de precisão.



        string expFilter = "&f_E=2%2C3%2C4";



        string locationParam = options.Scope == "International" ? "Worldwide" : "Brasil";

        string wtParam = (options.Scope != "International" && isSuperQuery && searchKeyword.Contains("Campinas", StringComparison.OrdinalIgnoreCase)) ? "" : "&f_WT=2";







        int pageNum = options.PageNumber > 1 ? options.PageNumber : 1;



        int startOffset = (pageNum - 1) * 25;







        string url;



        if (isCustomUrl)



        {



            url = options.CustomSearchUrl!.Trim();



            // Normalizar /jobs/search-results/ para /jobs/search/ para assegurar que a lista de 25 vagas seja renderizada no desktop



            if (url.Contains("/jobs/search-results/"))



            {



                url = url.Replace("/jobs/search-results/", "/jobs/search/");



            }







            // Aplicar paginação na URL personalizada



            if (Regex.IsMatch(url, @"([?&])start=\d+"))



            {



                url = Regex.Replace(url, @"([?&])start=\d+", $"$1start={startOffset}");



            }



            else if (startOffset > 0)



            {



                char sep = url.Contains("?") ? '&' : '?';



                url = $"{url}{sep}start={startOffset}";



            }



        }



        else



        {



            string paginationParam = startOffset > 0 ? $"&start={startOffset}" : "";



            url = $"https://www.linkedin.com/jobs/search/?keywords={Uri.EscapeDataString(searchKeyword)}&location={locationParam}{wtParam}&f_AL=true{expFilter}{dateParam}{paginationParam}";



            AddLog($"[LINKEDIN LIVE] Buscando ({options.Scope} | {options.DatePosted} | Página {pageNum}): {url}");



        }







        if (pageNum > 1)



        {



            AddLog($"📄 [PAGINAÇÃO LINKEDIN] Navegando diretamente para a Página {pageNum} (Offset: start={startOffset}, Vagas {startOffset + 1} a {startOffset + 25})...");



        }







        try



        {



            await page.GotoAsync(url, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });



            AddLog($"[LINKEDIN LIVE] Página carregada: {page.Url}");



        }



        catch (Exception ex)



        {



            AddLog($"[AVISO NAVEGAÇÃO BUSCA] {ex.Message}");



        }



        ct.ThrowIfCancellationRequested();







        // 0. Caso seja Página > 1, confirmar que o botão da página está ativo ou clicar no seletor



        if (pageNum > 1)



        {



            try



            {



                var pageBtn = page.Locator($"button[aria-label*='Página {pageNum}'], button[aria-label*='Page {pageNum}'], button[data-test-pagination-page-btn='{pageNum}'], ul.artdeco-pagination__pages button:has-text('{pageNum}')").First;



                if (await pageBtn.CountAsync() > 0 && await pageBtn.IsVisibleAsync())



                {



                    string ariaCurrent = await pageBtn.GetAttributeAsync("aria-current") ?? "";



                    if (!ariaCurrent.Equals("true", StringComparison.OrdinalIgnoreCase))



                    {



                        AddLog($"📄 [PAGINAÇÃO LINKEDIN] Confirmando clique no botão da Página {pageNum} na barra do LinkedIn...");



                        await pageBtn.ClickAsync();



                        await Task.Delay(2000, ct);



                    }



                }



            }



            catch { }



        }







        // 1. Aguardar explicitamente que os cartões de vagas apareçam no DOM (suporta novo layout SDUI /jobs/search-results e layout clássico)
        string sduiCardSelector = "div[role='button'][componentkey^='job-card-component-ref-']";
        string cardSelector = $"{sduiCardSelector}, div.job-card-container, div[data-job-id], li[data-occludable-job-id], li.jobs-search-results__list-item, div.job-card-list__entity-lockup, div.scaffold-layout__list-container li, ul.jobs-search__results-list li, ul.jobs-search-results__list li, a[href*='/jobs/view/']";



        try



        {



            await page.WaitForSelectorAsync(cardSelector, new() { Timeout = 15000 });



        }



        catch { }







        await Task.Delay(2000, ct);







        string activeCardSelector = (await page.Locator(sduiCardSelector).CountAsync() > 0) ? sduiCardSelector : cardSelector;

        // 2. Rolagem progressiva inteligente usando ScrollIntoView no último card visível (destrava o occlusion rendering do LinkedIn)
        AddLog("[LINKEDIN LIVE] Rolando lista de resultados para renderizar todos os 25 cards da página (Scroll progressivo)...");

        for (int scrollRound = 0; scrollRound < 6; scrollRound++)
        {
            ct.ThrowIfCancellationRequested();
            if (activeCardSelector != sduiCardSelector && await page.Locator(sduiCardSelector).CountAsync() > 0)
            {
                activeCardSelector = sduiCardSelector;
            }
            var currentCards = page.Locator(activeCardSelector);
            int count = await currentCards.CountAsync();
            if (count > 0)
            {
                try
                {
                    await currentCards.Nth(count - 1).ScrollIntoViewIfNeededAsync(new() { Timeout = 3000 });
                }
                catch { }
            }
            await Task.Delay(700, ct);
        }

        await Task.Delay(1500, ct);

        // Suportar tanto seletores do layout novo SDUI quanto do layout clássico
        var cards = await page.Locator(activeCardSelector).AllAsync();



        



        // Se a busca estrita retornar 0 cards, tentar expansão automática para 'desenvolvedor .NET' (apenas no modo padrão)



        if (cards.Count == 0 && options.TargetStack != "Auto" && !isSuperQuery && !isCustomUrl)



        {



            AddLog($"🔄 [EXPANSÃO DE BUSCA] 0 cards para '{searchKeyword}'. Expandindo busca para 'desenvolvedor .NET' no Brasil...");



            string broaderUrl = $"https://www.linkedin.com/jobs/search/?keywords={Uri.EscapeDataString("desenvolvedor .NET")}&location=Brasil&f_WT=2&f_AL=true{expFilter}{dateParam}";



            try



            {



                await page.GotoAsync(broaderUrl, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });



                await page.WaitForSelectorAsync(cardSelector, new() { Timeout = 12000 });



                for (int scrollRound = 0; scrollRound < 6; scrollRound++)



                {



                    ct.ThrowIfCancellationRequested();



                    var currentCards = page.Locator(cardSelector);



                    int count = await currentCards.CountAsync();



                    if (count > 0)



                    {



                        try { await currentCards.Nth(count - 1).ScrollIntoViewIfNeededAsync(new() { Timeout = 3000 }); } catch { }



                    }



                    await Task.Delay(700, ct);



                }



                await Task.Delay(1500, ct);



                cards = await page.Locator(cardSelector).AllAsync();



                url = broaderUrl;



            }



            catch { }



        }







        AddLog($"[LINKEDIN LIVE] {cards.Count} cards carregados na página!");







        // Registrar busca no banco de dados para rastreabilidade



        try



        {



            using var qScope = _serviceProvider.CreateScope();



            var qDb = qScope.ServiceProvider.GetRequiredService<JobHunterDbContext>();



            qDb.JobSearchQueries.Add(new JobSearchQuery



            {



                Platform = "LinkedIn",



                SearchUrl = url,



                QueryParams = isCustomUrl ? $"[Link Salvo / Sugestão LinkedIn] [Pág. {pageNum}]" : (isSuperQuery ? $"[Super Filtro] {searchKeyword} [Pág. {pageNum}]" : $"keywords={searchKeyword}&location={locationParam}{wtParam}&f_AL=true{expFilter}{dateParam}&start={startOffset}"),



                Scope = options.Scope,



                TargetStack = isCustomUrl ? $"Link Salvo [Pág. {pageNum}]" : (isSuperQuery ? $"Super Filtro [Pág. {pageNum}]" : (pageNum > 1 ? $"{options.TargetStack} [Pág. {pageNum}]" : options.TargetStack)),



                DatePosted = options.DatePosted,



                ResultsFound = cards.Count,



                CreatedAt = DateTime.UtcNow



            });



            await qDb.SaveChangesAsync(ct);



            AddLog($"💾 [HISTÓRICO DE BUSCAS] URL da consulta registrada no SQL Server com {cards.Count} card(s)!");



        }



        catch (Exception ex)



        {



            AddLog($"[AVISO HISTÓRICO] Erro ao registrar consulta no banco: {ex.Message}");



        }







        // Extração em lote de alta performance via JavaScript no navegador (execução em 50ms)



        AddLog("[LINKEDIN LIVE] Extraindo informações detalhadas dos cartões via renderizador...");



        var rawCardsJson = await page.EvaluateAsync<System.Text.Json.JsonElement>(@"() => {
            const seen = new Set();
            const list = [];

            // 1. Novo layout SDUI do LinkedIn (/jobs/search-results/)
            const sduiCards = Array.from(document.querySelectorAll('div[role=""button""][componentkey^=""job-card-component-ref-""]'));
            if (sduiCards.length > 0) {
                for (const item of sduiCards) {
                    const ck = item.getAttribute('componentkey') || '';
                    const idMatch = ck.match(/job-card-component-ref-(\d+)/);
                    const id = idMatch ? idMatch[1] : '';
                    if (!id) continue;
                    const cleanUrl = 'https://www.linkedin.com/jobs/view/' + id + '/';
                    if (seen.has(cleanUrl)) continue;
                    seen.add(cleanUrl);

                    const ps = Array.from(item.querySelectorAll('p')).map(p => (p.innerText || '').trim()).filter(Boolean);
                    let rawTitle = ps.length > 0 ? ps[0] : ((item.innerText || '').split('\n')[0] || '');
                    const titleLines = rawTitle.split('\n').map(s => s.trim()).filter(Boolean);
                    let title = titleLines.length > 0 ? titleLines[titleLines.length - 1] : rawTitle.trim();
                    title = title
                        .replace(/^Selecionada,\s*/i, '')
                        .replace(/^Selected,\s*/i, '')
                        .replace(/\s*\(vaga verificada\)\s*$/i, '')
                        .replace(/\s*\(verified job\)\s*$/i, '')
                        .trim();

                    const company = ps.length > 1 ? ps[1].split('\n')[0].trim() : 'Empresa Confidencial';
                    const location = ps.length > 2 ? ps[2].split('\n')[0].trim() : 'Brasil (Remoto)';
                    const text = (item.innerText || '');
                    const isEasyApply = text.includes('Candidatura simplificada') || text.includes('Easy Apply') || !!item.querySelector('[aria-label*=""Candidatura simplificada""], [aria-label*=""Easy Apply""]');

                    if (title && cleanUrl) {
                        list.push({ id, title, company, location, url: cleanUrl, text, isEasyApply });
                    }
                }
                return list;
            }

            // 2. Fallback: Layout clássico do LinkedIn (/jobs/search/)
            let items = Array.from(document.querySelectorAll('div.job-card-container, div[data-job-id], li[data-occludable-job-id], li.jobs-search-results__list-item, div.job-card-list__entity-lockup, div.scaffold-layout__list-container li, ul.jobs-search__results-list li, ul.jobs-search-results__list li'));
            if (items.length === 0) {
                items = Array.from(document.querySelectorAll('a[href*=""/jobs/view/""]')).map(a => a.closest('li') || a.closest('div') || a);
            }

            for (const item of items) {
                const link = item.querySelector('a.job-card-container__link, a[href*=""/jobs/view/""], a.job-card-list__title, a');
                if (!link) continue;
                let href = link.getAttribute('href') || '';
                if (!href.includes('/jobs/view/')) continue;
                if (href.startsWith('/')) href = 'https://www.linkedin.com' + href;
                const cleanUrl = href.split('?')[0];
                if (seen.has(cleanUrl)) continue;
                seen.add(cleanUrl);

                const titleEl = item.querySelector('a.job-card-list__title, .job-card-container__link strong, [data-test-app-aware-link], strong, h3, h4');
                let title = titleEl ? titleEl.innerText.trim() : (link.innerText || '').split('\n')[0].trim();
                if (title.includes('\n')) title = title.split('\n')[0].trim();

                const companyEl = item.querySelector('.job-card-container__primary-description, .artdeco-entity-lockup__subtitle, [class*=""company""]');
                const company = companyEl ? companyEl.innerText.trim() : 'Empresa Confidencial';

                const locationEl = item.querySelector('.job-card-container__metadata-item, [class*=""location""]');
                const location = locationEl ? locationEl.innerText.trim() : 'Brasil (Remoto)';

                const text = (item.innerText || '');
                const isEasyApply = text.includes('Candidatura simplificada') || text.includes('Easy Apply') || !!item.querySelector('[aria-label*=""Candidatura simplificada""], [aria-label*=""Easy Apply""]');

                const idMatch = cleanUrl.match(/(\d{8,})/);
                const id = idMatch ? idMatch[1] : (item.getAttribute('data-job-id') || item.getAttribute('data-occludable-job-id') || '');

                if (title && cleanUrl) {
                    list.push({ id, title, company, location, url: cleanUrl, text, isEasyApply });
                }
            }
            return list;
        }");







        var results = new List<ScrapedJob>();







        if (rawCardsJson.ValueKind == System.Text.Json.JsonValueKind.Array)



        {



            foreach (var el in rawCardsJson.EnumerateArray())



            {



                string id = el.TryGetProperty("id", out var idP) ? idP.GetString() ?? "" : "";



                string title = el.TryGetProperty("title", out var tP) ? tP.GetString() ?? "" : "";



                string company = el.TryGetProperty("company", out var cP) ? cP.GetString() ?? "" : "Empresa Confidencial";



                string location = el.TryGetProperty("location", out var lP) ? lP.GetString() ?? "" : "Brasil (Remoto)";



                string jobLink = el.TryGetProperty("url", out var uP) ? uP.GetString() ?? "" : "";



                string cardText = el.TryGetProperty("text", out var txP) ? txP.GetString() ?? "" : "";



                bool isEasyApply = el.TryGetProperty("isEasyApply", out var eaP) && eaP.GetBoolean();







                if (string.IsNullOrEmpty(id)) id = Guid.NewGuid().ToString().Substring(0, 8);



                if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(jobLink)) continue;







                if (!isEasyApply)



                {



                    AddLog($"🟣 [FILTRO EASY APPLY] Descartando: '{title}' ({company}) -> Vaga externa sem candidatura simplificada.");



                    await RecordAuditAsync(title, company, location, jobLink, "Descartada", "Vaga Externa (Redireciona para site próprio da empresa, sem Easy Apply direto)");



                    continue;



                }







                results.Add(new ScrapedJob(



                    id,



                    title,



                    company,



                    location,



                    jobLink,



                    string.IsNullOrWhiteSpace(cardText) ? $"{title} na empresa {company}." : cardText,



                    true



                ));



            }



        }







        AddLog($"[LINKEDIN LIVE] {results.Count} vaga(s) Easy Apply elegíveis extraídas para triagem!");



        return results;



    }







    private async Task RecordAuditAsync(string title, string company, string location, string url, string decision, string reason, string details = "")



    {



        try



        {



            using var auditScope = _serviceProvider.CreateScope();



            var auditDb = auditScope.ServiceProvider.GetRequiredService<JobHunterDbContext>();



            auditDb.JobAuditLogs.Add(new JobAuditLog



            {



                JobTitle = string.IsNullOrWhiteSpace(title) ? "Vaga Sem Título" : title,



                Company = string.IsNullOrWhiteSpace(company) ? "Empresa Confidencial" : company,



                Location = location,



                JobUrl = url,



                Platform = "LinkedIn",



                Decision = decision,



                RejectionReason = reason,



                MatchDetails = details,



                CreatedAt = DateTime.UtcNow



            });



            await auditDb.SaveChangesAsync();







            string logDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");



            if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);



            string logFile = Path.Combine(logDir, "audit_log.txt");



            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{decision.ToUpper()}] {title} | {company} | Local: {location} | Motivo: {reason} | URL: {url}\n";



            await File.AppendAllTextAsync(logFile, line);



        }



        catch { }



    }







    private async Task<List<ScrapedJob>> ScrapeIndeedLiveAsync(IPage page, HuntOptions options, CancellationToken ct)



    {



        bool isCustomUrl = !string.IsNullOrWhiteSpace(options.CustomSearchUrl);



        string searchKeyword = "";



        bool isSuperQuery = !string.IsNullOrWhiteSpace(options.CustomQuery);







        if (isCustomUrl)



        {



            AddLog($"🎯 [LINK SALVO / SUGESTÃO INDEED] Navegando diretamente para a URL personalizada:");



            AddLog($"   👉 {options.CustomSearchUrl!.Trim()}");



        }



        else if (isSuperQuery)



        {



            searchKeyword = options.CustomQuery!.Trim();



            AddLog($"⚡ [SUPER FILTRO ATIVADO] Utilizando Query Booleana personalizada no Indeed:");



            AddLog($"   👉 {searchKeyword}");



        }



        else if (options.Scope == "International")



        {



            searchKeyword = options.TargetStack switch



            {



                "React" => ".NET React Developer",



                "Angular" => ".NET Angular Developer",



                "Backend" => ".NET Backend Developer",



                _ => ".NET Developer"



            };



        }



        else



        {



            searchKeyword = options.TargetStack switch



            {



                "React" => "desenvolvedor .NET React",



                "Angular" => "desenvolvedor .NET Angular",



                "Backend" => "desenvolvedor .NET Backend",



                _ => "desenvolvedor .NET"



            };



        }







        string domain = options.Scope == "International" ? "https://www.indeed.com/jobs" : "https://br.indeed.com/jobs";



        string loc = options.Scope == "International" ? "Remote" : "Remoto";



        string fromAgeParam = options.DatePosted switch



        {



            "past24h" => "&fromage=1",



            "pastWeek" => "&fromage=7",



            "pastMonth" => "&fromage=14",



            _ => ""



        };







        int pageNum = options.PageNumber > 1 ? options.PageNumber : 1;



        int startOffset = (pageNum - 1) * 10;



        string paginationParam = startOffset > 0 ? $"&start={startOffset}" : "";







        string url;



        if (isCustomUrl)



        {



            url = options.CustomSearchUrl!.Trim();



            if (!url.Contains("iafilter=1"))



            {



                char sep = url.Contains("?") ? '&' : '?';



                url = $"{url}{sep}iafilter=1";



            }



            if (startOffset > 0 && !url.Contains("start="))



            {



                url = $"{url}&start={startOffset}";



            }



        }



        else



        {



            url = $"{domain}?q={Uri.EscapeDataString(searchKeyword)}&l={Uri.EscapeDataString(loc)}&iafilter=1&sort=date{fromAgeParam}{paginationParam}";



        }







        AddLog($"[INDEED LIVE] Buscando ({options.Scope} | {options.DatePosted} | Página {pageNum}): {url}");



        if (pageNum > 1)



        {



            AddLog($"📄 [PAGINAÇÃO INDEED] Navegando diretamente para a Página {pageNum} (Offset: start={startOffset})...");



        }







        try



        {



            await page.GotoAsync(url, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });



            AddLog($"[INDEED LIVE] Página carregada: {page.Url}");



        }



        catch (Exception ex)



        {



            AddLog($"[AVISO NAVEGAÇÃO BUSCA INDEED] {ex.Message}");



        }



        ct.ThrowIfCancellationRequested();







        string cardSelector = "div.job_seen_beacon, td.resultContent, div.cardOutline, li.css-5lfssm, div[data-testid='sliderFlex']";



        try



        {



            await page.WaitForSelectorAsync(cardSelector, new() { Timeout = 15000 });



        }



        catch { }







        await Task.Delay(2000, ct);







        // Rolagem progressiva inteligente



        AddLog("[INDEED LIVE] Rolando lista de resultados para renderizar todos os cards da página...");



        for (int scrollRound = 0; scrollRound < 5; scrollRound++)



        {



            ct.ThrowIfCancellationRequested();



            var currentCards = page.Locator(cardSelector);



            int count = await currentCards.CountAsync();



            if (count > 0)



            {



                try { await currentCards.Nth(count - 1).ScrollIntoViewIfNeededAsync(new() { Timeout = 2500 }); } catch { }



            }



            await Task.Delay(600, ct);



        }



        await Task.Delay(1500, ct);







        var cards = await page.Locator(cardSelector).AllAsync();



        AddLog($"[INDEED LIVE] {cards.Count} cards carregados na página!");







        try



        {



            using var qScope = _serviceProvider.CreateScope();



            var qDb = qScope.ServiceProvider.GetRequiredService<JobHunterDbContext>();



            qDb.JobSearchQueries.Add(new JobSearchQuery



            {



                Platform = "Indeed",



                SearchUrl = url,



                QueryParams = isCustomUrl ? $"[Link Salvo / Sugestão Indeed] [Pág. {pageNum}]" : (isSuperQuery ? $"[Super Filtro] {searchKeyword} [Pág. {pageNum}]" : $"q={searchKeyword}&l={loc}&iafilter=1&sort=date{fromAgeParam}&start={startOffset}"),



                Scope = options.Scope,



                TargetStack = isCustomUrl ? $"Link Salvo [Pág. {pageNum}]" : (isSuperQuery ? $"Super Filtro [Pág. {pageNum}]" : (pageNum > 1 ? $"{options.TargetStack} [Pág. {pageNum}]" : options.TargetStack)),



                DatePosted = options.DatePosted,



                ResultsFound = cards.Count,



                CreatedAt = DateTime.UtcNow



            });



            await qDb.SaveChangesAsync(ct);



            AddLog($"💾 [HISTÓRICO DE BUSCAS] URL da consulta registrada no SQL Server com {cards.Count} card(s)!");



        }



        catch (Exception ex)



        {



            AddLog($"[AVISO HISTÓRICO] Erro ao registrar consulta no banco: {ex.Message}");



        }







        AddLog("[INDEED LIVE] Extraindo informações detalhadas dos cartões via renderizador...");



        var rawCardsJson = await page.EvaluateAsync<System.Text.Json.JsonElement>(@"() => {



            let items = Array.from(document.querySelectorAll('div.job_seen_beacon, td.resultContent, div.cardOutline, li.css-5lfssm, div[data-testid=""sliderFlex""]'));



            if (items.length === 0) {



                items = Array.from(document.querySelectorAll('a[href*=""/rc/clk""], a[href*=""/viewjob""]')).map(a => a.closest('div.job_seen_beacon') || a.closest('td.resultContent') || a.closest('li') || a);



            }



            const seen = new Set();



            const list = [];







            for (const item of items) {



                const link = item.querySelector('a.jcs-JobTitle, h2.jobTitle a, a[data-jk], a[href*=""/viewjob""], a[href*=""/rc/clk""], a');



                if (!link) continue;







                let jk = link.getAttribute('data-jk') || item.getAttribute('data-jk') || '';



                let href = link.getAttribute('href') || '';







                if (!jk && href) {



                    const match = href.match(/jk=([a-zA-Z0-9]+)/);



                    if (match) jk = match[1];



                }







                let cleanUrl = '';



                if (jk) {



                    cleanUrl = `https://br.indeed.com/viewjob?jk=${jk}`;



                } else if (href) {



                    if (href.startsWith('/')) href = 'https://br.indeed.com' + href;



                    cleanUrl = href.split('&')[0];



                }







                if (!cleanUrl || seen.has(cleanUrl)) continue;



                seen.add(cleanUrl);







                const titleEl = item.querySelector('h2.jobTitle span[title], h2.jobTitle a span, h2.jobTitle, a.jcs-JobTitle, strong, h3');



                let title = titleEl ? titleEl.innerText.trim() : (link.innerText || '').split('\n')[0].trim();



                if (title.includes('\n')) title = title.split('\n')[0].trim();







                const companyEl = item.querySelector('[data-testid=""company-name""], .companyName, span.css-63koeb, [class*=""company""]');



                const company = companyEl ? companyEl.innerText.trim() : 'Empresa Confidencial';







                const locationEl = item.querySelector('[data-testid=""text-location""], .companyLocation, [class*=""location""]');



                const location = locationEl ? locationEl.innerText.trim() : 'Brasil (Remoto)';







                const text = (item.innerText || '');



                // Como a busca foi disparada com &iafilter=1, o Indeed já filtra na base apenas vagas com Candidatura Simplificada



                const isEasyApply = true;







                const id = jk || Math.random().toString(36).substring(2, 10);







                if (title && cleanUrl) {



                    list.push({ id, title, company, location, url: cleanUrl, text, isEasyApply });



                }



            }



            return list;



        }");







        var results = new List<ScrapedJob>();



        if (rawCardsJson.ValueKind == System.Text.Json.JsonValueKind.Array)



        {



            foreach (var el in rawCardsJson.EnumerateArray())



            {



                string id = el.TryGetProperty("id", out var idP) ? idP.GetString() ?? "" : "";



                string title = el.TryGetProperty("title", out var tP) ? tP.GetString() ?? "" : "";



                string company = el.TryGetProperty("company", out var cP) ? cP.GetString() ?? "" : "Empresa Confidencial";



                string location = el.TryGetProperty("location", out var lP) ? lP.GetString() ?? "" : "Brasil (Remoto)";



                string jobLink = el.TryGetProperty("url", out var uP) ? uP.GetString() ?? "" : "";



                string cardText = el.TryGetProperty("text", out var txP) ? txP.GetString() ?? "" : "";



                bool isEasyApply = el.TryGetProperty("isEasyApply", out var eaP) && eaP.GetBoolean();







                if (string.IsNullOrEmpty(id)) id = Guid.NewGuid().ToString().Substring(0, 8);



                if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(jobLink)) continue;







                if (!isEasyApply)



                {



                    AddLog($"🟣 [FILTRO INDEED APPLY] Descartando: '{title}' ({company}) -> Vaga sem candidatura simplificada Indeed.");



                    await RecordAuditAsync(title, company, location, jobLink, "Descartada", "Vaga sem Indeed Apply (Redirecionamento externo)");



                    continue;



                }







                results.Add(new ScrapedJob(



                    id,



                    title,



                    company,



                    location,



                    jobLink,



                    string.IsNullOrWhiteSpace(cardText) ? $"{title} na empresa {company}." : cardText,



                    true



                ));



            }



        }







        return results;



    }







    private async Task<EasyApplyResult> ProcessIndeedApplyAsync(



        IPage page,



        ScrapedJob job,



        string cvDir,



        string initialCvFileName,



        string initialStack,



        CandidateProfile profile,



        CancellationToken ct)



    {



        ct.ThrowIfCancellationRequested();



        AddLog($"🌐 [INDEED APPLY] Acessando vaga: {job.Url}");







        try



        {



            await page.GotoAsync(job.Url, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });



        }



        catch (Exception ex)



        {



            AddLog($"[AVISO NAVEGAÇÃO] {ex.Message}");



        }







        FocusBrowserWindow();



        await Task.Delay(2000, ct);







        // 1. Extração da Descrição Completa no Indeed



        string liveDescription = "";



        try



        {



            var descEl = page.Locator("#jobDescriptionText, div.jobsearch-jobDescriptionText, div[data-testid='jobsearch-JobComponent-description']").First;



            if (await descEl.IsVisibleAsync())



            {



                liveDescription = (await descEl.InnerTextAsync()).Trim();



                AddLog($"📋 [DESCRIÇÃO LIVE] {liveDescription.Length} caracteres extraídos da página do Indeed.");



            }



        }



        catch { }







        if (string.IsNullOrWhiteSpace(liveDescription))



        {



            liveDescription = job.Desc;



        }







        // 2. Análise do Perfil da Vaga, Stack e CV Recomendado



        var analysis = AnalyzeJob(job.Title, liveDescription, job.Company, job.Location);



        string cvFileName = analysis.CvFileName;



        string detectedStack = analysis.Stack;



        string detectedLang = analysis.Language;



        int enScore = analysis.EnScore;



        int ptScore = analysis.PtScore;







        string cvFullPath = Path.Combine(cvDir, cvFileName);



        if (!File.Exists(cvFullPath))



        {



            var files = Directory.GetFiles(cvDir, "*.docx");



            if (files.Length > 0)



            {



                cvFullPath = files.FirstOrDefault(f => f.Contains("NET_Backend")) ?? files[0];



                cvFileName = Path.GetFileName(cvFullPath);



            }



        }







        AddLog($"🧠 [INTELIGÊNCIA CV] Idioma: {detectedLang} | Stack: {detectedStack} | Currículo Selecionado: {cvFileName}");







        // 3. Verificação de Requisitos Mínimos (.NET / C#)



        string normDesc = liveDescription.ToLowerInvariant();



        bool mentionsDotNet = normDesc.Contains(".net") || normDesc.Contains("c#") || normDesc.Contains("csharp") || normDesc.Contains("dotnet") || normDesc.Contains("asp.net");



        if (!mentionsDotNet && liveDescription.Length > 200)



        {



            AddLog($"🛡️ [DESCARTADA] Anúncio não menciona .NET ou C#. Pulando vaga...");



            return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLang, enScore, ptScore, WasDiscardedStack: true);



        }







        // 4. Localizar e Clicar no Botão de Candidatura Simplificada



        // Fechar banner de cookies se existir



        try



        {



            var cookieBtn = page.Locator("#onetrust-accept-btn-handler, button:has-text('Aceitar todos os cookies'), button:has-text('Aceitar cookies'), #onetrust-close-btn-container button").First;



            if (await cookieBtn.CountAsync() > 0 && await cookieBtn.IsVisibleAsync())



            {



                await cookieBtn.ClickAsync();



                AddLog("🍪 [COOKIES INDEED] Banner de cookies fechado.");



                await Task.Delay(500, ct);



            }



        }



        catch { }







        string[] applyButtonSelectors = new[]



        {



            "button#indeedApplyButton",



            "button[data-testid='indeedApplyButton']",



            ".jobsearch-IndeedApplyButton-contentWrapper button",



            "span.ia-IndeedApplyButton button",



            "#jobsearch-ViewJobButtons-container button:not([data-testid='saveJobButton'])",



            "div#indeedApplyButton button",



            "div#indeedApplyButton",



            "button:has-text('Candidate-se facilmente')",



            "button:has-text('Candidate-se agora')",



            "button:has-text('Candidate-se')",



            "button:has-text('Candidatar-se agora')",



            "button:has-text('Candidatar-se')",



            "button:has-text('Candidatura simplificada')",



            "button:has-text('Candidatura fácil')",



            "button:has-text('Apply now')",



            "button:has-text('Easily apply')",



            "button:has-text('Apply')",



            "button[aria-label*='candidat' i]",



            "button[aria-label*='apply' i]",



            "a#indeedApplyButton",



            "a[data-testid='indeedApplyButton']",



            "a:has-text('Candidate-se facilmente')",



            "a:has-text('Candidate-se agora')",



            "a:has-text('Candidate-se')",



            "a:has-text('Candidatar-se')",



            "a[aria-label*='candidat' i]",



            "[data-indeed-apply-joburl]"



        };







        ILocator? applyBtn = null;



        AddLog("🔍 [INDEED APPLY] Aguardando carregamento do botão de candidatura...");



        for (int retryWait = 0; retryWait < 8; retryWait++)



        {



            ct.ThrowIfCancellationRequested();



            foreach (var sel in applyButtonSelectors)



            {



                var candidate = page.Locator(sel).First;



                if (await candidate.CountAsync() > 0 && await candidate.IsVisibleAsync())



                {



                    string btnTxt = (await candidate.InnerTextAsync()).Trim().ToLowerInvariant();



                    string aria = (await candidate.GetAttributeAsync("aria-label") ?? "").ToLowerInvariant();



                    bool isExternal = btnTxt.Contains("site da empresa") || btnTxt.Contains("company site") || btnTxt.Contains("site externo") || btnTxt.Contains("no site da") || aria.Contains("site da empresa") || aria.Contains("company site");

                    if (isExternal) continue;



                    if (!btnTxt.Contains("salvar") && !btnTxt.Contains("save") && !aria.Contains("salvar") && !aria.Contains("save"))



                    {



                        applyBtn = candidate;



                        string displayTxt = btnTxt.Length > 30 ? btnTxt.Substring(0, 30) : btnTxt;



                        AddLog($"🎯 [BOTÃO LOCALIZADO] Seletor '{sel}' (Texto: '{displayTxt}')");



                        break;



                    }



                }



            }







            if (applyBtn != null) break;



            await Task.Delay(1000, ct);



        }







        if (applyBtn == null)



        {



            var extBtn = page.Locator("button:has-text('site da empresa'), a:has-text('site da empresa'), button:has-text('company site'), a:has-text('company site'), [data-testid*='apply-external']").First;



            if (await extBtn.CountAsync() > 0 && await extBtn.IsVisibleAsync())



            {



                AddLog($"⚠️ [VAGA EXTERNA] Esta vaga redireciona para o site da empresa ({job.Company}), sem Indeed Apply direto.");



                return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLang, enScore, ptScore);



            }







            try



            {



                var visibleButtons = await page.EvaluateAsync<string[]>(@"() => {



                    return Array.from(document.querySelectorAll('button, a.ia-IndeedApplyButton, [role=""button""]'))



                        .filter(el => el.offsetParent !== null)



                        .map(el => (el.tagName + ': ' + (el.innerText || el.getAttribute('aria-label') || el.id || el.className)).trim().substring(0, 45))



                        .slice(0, 8);



                }");



                if (visibleButtons != null && visibleButtons.Length > 0)



                {



                    AddLog($"🔍 [ELEMENTOS NA PÁGINA] {string.Join(" | ", visibleButtons)}");



                }



            }



            catch { }







            AddLog($"⚠️ [BOTÃO NÃO LOCALIZADO] Botão de candidatura do Indeed não visível na página após aguardar carregamento.");



            return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLang, enScore, ptScore);



        }







        AddLog("🚀 [INDEED APPLY] Clicando no botão de candidatura...");

        IPage applyTargetPage = page;

        IPage? popup = null;

        string? applyHref = null;

        try { applyHref = await applyBtn.GetAttributeAsync("href"); } catch { }



        try

        {

            var popupTask = page.Context.WaitForPageAsync(new() { Timeout = 5000 });

            try { await applyBtn.ScrollIntoViewIfNeededAsync(new() { Timeout = 2000 }); } catch { }

            await applyBtn.ClickAsync();

            popup = await popupTask;

            if (popup != null)

            {

                applyTargetPage = popup;

                AddLog("🪟 [JANELA POPUP DETECTADA] Formulário de candidatura aberto em nova janela.");

                await applyTargetPage.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

            }

        }

        catch

        {

            await Task.Delay(2500, ct);

        }



        // 1. Sincronização de Nova Aba (Indeed frequentemente abre formulário em nova aba/janela)

        if (page.Context.Pages.Count > 1)

        {

            applyTargetPage = page.Context.Pages.Last();

            AddLog($"🪟 [NOVA ABA DETECTADA] Foco direcionado para aba de candidatura ({page.Context.Pages.Count} abas abertas): {applyTargetPage.Url}");

            try { await applyTargetPage.BringToFrontAsync(); } catch { }

            try { await applyTargetPage.WaitForLoadStateAsync(LoadState.DOMContentLoaded); } catch { }

        }

        else if (!string.IsNullOrWhiteSpace(applyHref) && applyHref.StartsWith("http") && (applyHref.Contains("apply") || applyHref.Contains("indeed.com")))

        {

            if (!page.Url.Contains("apply") && !page.Url.Contains("smartapply"))

            {

                AddLog($"🌐 [NAVEGAÇÃO DIRETA] Abrindo link de candidatura: {applyHref.Split('?')[0]}");

                try { await page.GotoAsync(applyHref, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 }); } catch { }

                applyTargetPage = page;

            }

        }



        // 5. Loop de Passos do Formulário Indeed Apply (Até 12 etapas)

        bool isSuccess = false;

        bool cvHandled = false;

        bool cvVerified = false;

        int cvEditAttempts = 0;

        try

        {

            for (int step = 1; step <= 12; step++)

            {

                ct.ThrowIfCancellationRequested();

                await Task.Delay(1500, ct);



                // Sempre sincronizar com a aba mais recente aberta pelo Indeed

                if (page.Context.Pages.Count > 1)

                {

                    var latest = page.Context.Pages.Last();

                    if (latest != applyTargetPage && !latest.IsClosed)

                    {

                        applyTargetPage = latest;

                        AddLog($"🪟 [SINCRONIZANDO ABA] Foco atualizado para: {applyTargetPage.Url.Split('?')[0]}");

                        try { await applyTargetPage.BringToFrontAsync(); } catch { }

                    }

                }



                // Localizar frame se o formulário estiver embutido em iframe (evitar hijacking em páginas diretas)

                bool isDirectApplyPage = applyTargetPage.Url.Contains("smartapply.indeed.com") || applyTargetPage.Url.Contains("indeedapply") || applyTargetPage.Url.Contains("/apply/");

                IFrame? applyFrame = null;

                if (!isDirectApplyPage)

                {

                    foreach (var f in applyTargetPage.Frames)

                    {

                        if (f == applyTargetPage.MainFrame) continue;

                        string fUrl = f.Url.ToLowerInvariant();

                        string fName = f.Name.ToLowerInvariant();

                        if (fUrl.Contains("indeedapply") || fUrl.Contains("smartapply") || fUrl.Contains("/apply/"))

                        {

                            applyFrame = f;

                            break;

                        }

                    }

                }



                ILocator FormLocator(string sel)

                {

                    if (applyFrame != null)

                    {

                        return applyFrame.Locator(sel);

                    }

                    return applyTargetPage.Locator(sel);

                }



                // a) Checagem de Confirmação de Sucesso

                string currentUrl = applyTargetPage.Url.ToLowerInvariant();

                bool isConfirmationUrl = currentUrl.Contains("confirmation") || currentUrl.Contains("post-apply") || currentUrl.Contains("success");

                

                var successMessage = FormLocator("div:has-text('Sua candidatura foi enviada'), div:has-text('Candidatura enviada'), div:has-text('Your application was submitted'), div:has-text('Application submitted'), div[data-testid='completion-header'], div.ia-PostApply, h1:has-text('enviada'), h2:has-text('enviada')").First;

                if (isConfirmationUrl || (await successMessage.CountAsync() > 0 && await successMessage.IsVisibleAsync()))

                {

                    AddLog("🎉 [SUCESSO TOTAL] Candidatura confirmada e enviada com sucesso no Indeed!");

                    isSuccess = true;

                    break;

                }



                AddLog($"📝 [INDEED ETAPA {step}] Preenchendo campos da etapa atual... ({applyTargetPage.Url.Split('?')[0]})");



                // b) Preenchimento de Dados de Contato

                try

                {

                    var fn = FormLocator("input[name*='firstName'], input#input-firstName, input[id*='firstName'], input[autocomplete='given-name']").First;

                    if (await fn.CountAsync() > 0 && await fn.IsVisibleAsync() && string.IsNullOrWhiteSpace(await fn.InputValueAsync()))

                    {

                        await fn.FillAsync("Bruno");

                        AddLog("   👤 [NOME] 'Bruno' preenchido.");

                    }



                    var ln = FormLocator("input[name*='lastName'], input#input-lastName, input[id*='lastName'], input[autocomplete='family-name']").First;

                    if (await ln.CountAsync() > 0 && await ln.IsVisibleAsync() && string.IsNullOrWhiteSpace(await ln.InputValueAsync()))

                    {

                        await ln.FillAsync("Nascimento de Oliveira");

                        AddLog("   👤 [SOBRENOME] 'Nascimento de Oliveira' preenchido.");

                    }



                    var ph = FormLocator("input[type='tel'], input[name*='phoneNumber'], input#input-phoneNumber, input[id*='phone']").First;

                    if (await ph.CountAsync() > 0 && await ph.IsVisibleAsync() && string.IsNullOrWhiteSpace(await ph.InputValueAsync()))

                    {

                        await ph.FillAsync(profile.DadosPessoais.Telefone);

                        AddLog($"   📞 [TELEFONE] '{profile.DadosPessoais.Telefone}' preenchido.");

                    }



                    var em = FormLocator("input[type='email'], input[name*='email'], input#input-email").First;

                    if (await em.CountAsync() > 0 && await em.IsVisibleAsync() && string.IsNullOrWhiteSpace(await em.InputValueAsync()))

                    {

                        await em.FillAsync(profile.DadosPessoais.Email);

                        AddLog($"   📧 [E-MAIL] '{profile.DadosPessoais.Email}' preenchido.");

                    }



                    var locInput = FormLocator("input[name*='location'], input[id*='location'], input[name*='city'], input#input-city").First;

                    if (await locInput.CountAsync() > 0 && await locInput.IsVisibleAsync() && string.IsNullOrWhiteSpace(await locInput.InputValueAsync()))

                    {

                        await locInput.FillAsync($"{profile.DadosPessoais.Cidade}, {profile.DadosPessoais.Estado}");

                        AddLog($"   📍 [LOCALIZAÇÃO] '{profile.DadosPessoais.Cidade}, {profile.DadosPessoais.Estado}' preenchido.");

                    }

                }

                catch { }



                // c) Upload / Seleção de Currículo Inteligente (Indeed Resume Selection Module)

                if (!cvHandled && File.Exists(cvFullPath))

                {

                    try

                    {

                        bool isResumeStep = applyTargetPage.Url.Contains("resume") || 

                                            (await FormLocator("button:has-text('Opções de currículo'), button:has-text('Resume options'), [data-testid*='resume' i], input[type='file']").CountAsync()) > 0;



                        if (isResumeStep)

                        {

                            AddLog($"🧠 [INTELIGÊNCIA CV INDEED] Avaliando currículo dinâmico para a vaga ({detectedStack} | {detectedLang})...");

                            AddLog($"   📄 Currículo Alvo: {cvFileName}");



                            // 1. Checar se o card atual já contém o currículo alvo correspondente

                            string targetBaseName = Path.GetFileNameWithoutExtension(cvFileName).ToLowerInvariant();

                            string stackKey = detectedStack.ToLowerInvariant().Replace("dotnet_", "").Replace("fullstack_net_", "");



                            var resumeCards = await FormLocator("div[class*='resume' i], div[data-testid*='resume' i], div[class*='card' i]").AllAsync();

                            bool alreadySelected = false;



                            foreach (var card in resumeCards)

                            {

                                try

                                {

                                    string cardTxt = (await card.InnerTextAsync()).ToLowerInvariant();



                                    // REJEIÇÃO EXPRESSA: Nunca aceitar o currículo genérico pré-carregado ("Bruno Nascimento CV 2026.pdf")

                                    if (cardTxt.Contains("2026.pdf") || cardTxt.Contains("cv 2026") || (!cardTxt.Contains(".docx") && !cardTxt.Contains("angular") && !cardTxt.Contains("react") && !cardTxt.Contains("backend")))

                                    {

                                        continue;

                                    }



                                    if (cardTxt.Contains(targetBaseName) || (cardTxt.Contains(stackKey) && (detectedLang != "EN" || cardTxt.Contains("en"))))

                                    {

                                        if (cardTxt.Contains("carregado") || cardTxt.Contains("selecionado") || await card.Locator("[aria-checked='true'], [checked]").CountAsync() > 0)

                                        {

                                            AddLog($"✅ [INDEED CV] Currículo alvo '{cvFileName}' já está ativo e selecionado no Indeed!");

                                            alreadySelected = true;

                                            cvHandled = true;

                                            break;

                                        }

                                        else

                                        {

                                            AddLog($"🎯 [INDEED CV] Selecionando cartão existente correspondente: {cvFileName}...");

                                            await card.ClickAsync();

                                            await Task.Delay(1000, ct);

                                            alreadySelected = true;

                                            cvHandled = true;

                                            break;

                                        }

                                    }

                                }

                                catch { }

                            }



                            // 2. Se o currículo alvo não estiver selecionado, abrir 'Opções de currículo' -> 'Carregar um arquivo diferente'

                            if (!alreadySelected)

                            {

                                bool optionsClicked = await applyTargetPage.EvaluateAsync<bool>(@"() => {

                                    const buttons = Array.from(document.querySelectorAll('button, [role=""button""]'));

                                    for (const b of buttons) {

                                        const txt = (b.innerText || '').toLowerCase().trim();

                                        const aria = (b.getAttribute('aria-label') || '').toLowerCase().trim();

                                        if (txt.includes('opções de currículo') || txt.includes('opcoes de curriculo') || 

                                            txt.includes('resume options') || aria.includes('opções de currículo') || 

                                            aria.includes('resume options')) {

                                            b.scrollIntoView({ behavior: 'instant', block: 'center' });

                                            b.click();

                                            return true;

                                        }

                                    }

                                    return false;

                                }");



                                if (optionsClicked)

                                {

                                    AddLog("⚙️ [INDEED CV] Clicando em 'Opções de currículo' para trocar arquivo...");

                                    await Task.Delay(1000, ct);



                                    try

                                    {

                                        var fileChooserTask = applyTargetPage.WaitForFileChooserAsync(new() { Timeout = 5000 });

                                        bool uploadItemClicked = await applyTargetPage.EvaluateAsync<bool>(@"() => {

                                            const elements = Array.from(document.querySelectorAll('button, [role=""menuitem""], a, div, span, li'));

                                            for (const el of elements) {

                                                const txt = (el.innerText || '').toLowerCase().trim();

                                                if (txt.includes('carregar um arquivo diferente') || txt.includes('upload a different file') || 

                                                    txt.includes('carregar um arquivo') || txt.includes('upload resume') || 

                                                    txt.includes('carregar currículo') || txt.includes('carregar curriculo')) {

                                                    el.click();

                                                    return true;

                                                }

                                            }

                                            return false;

                                        }");



                                        if (uploadItemClicked)

                                        {

                                            AddLog($"📤 [INDEED CV] Selecionando 'Carregar um arquivo diferente' e vinculando: {cvFileName}...");

                                            var fileChooser = await fileChooserTask;

                                            if (fileChooser != null)

                                            {

                                                await fileChooser.SetFilesAsync(cvFullPath);

                                                AddLog($"✅ [INDEED CV] Arquivo '{cvFileName}' entregue com sucesso via FileChooser!");

                                                cvHandled = true;

                                                await Task.Delay(3500, ct);

                                            }

                                        }

                                    }

                                    catch (Exception exChooser)

                                    {

                                        AddLog($"⚠️ [INDEED CV FILECHOOSER] {exChooser.Message}. Tentando input[type='file']...");

                                        var fi = FormLocator("input[type='file']").First;

                                        if (await fi.CountAsync() > 0)

                                        {

                                            await fi.SetInputFilesAsync(cvFullPath);

                                            AddLog($"✅ [INDEED CV] Arquivo '{cvFileName}' vinculado ao input file!");

                                            cvHandled = true;

                                            await Task.Delay(2500, ct);

                                        }

                                    }

                                }

                                else

                                {

                                    // Fallback: tentar localizar input[type='file'] diretamente na página

                                    var directFileInputs = await FormLocator("input[type='file']").AllAsync();

                                    foreach (var fi in directFileInputs)

                                    {

                                        AddLog($"📄 [INDEED CV] Fazendo upload direto do currículo: {cvFileName}...");

                                        await fi.SetInputFilesAsync(cvFullPath);

                                        cvHandled = true;

                                        await Task.Delay(2500, ct);

                                    }

                                }

                            }

                        }

                    }

                    catch (Exception exCv)

                    {

                        AddLog($"[AVISO SELEÇÃO CV INDEED] {exCv.Message}");

                    }

                }



                // d) Perguntas de Triagem (Inputs de Texto e Número)

                try

                {

                    var textInputs = await FormLocator("input[type='text']:visible, input[type='number']:visible, textarea:visible").AllAsync();

                    foreach (var input in textInputs)

                    {

                        ct.ThrowIfCancellationRequested();

                        string currentVal = await input.InputValueAsync();

                        if (!string.IsNullOrWhiteSpace(currentVal)) continue;



                        string inputType = await input.GetAttributeAsync("type") ?? "text";

                        string question = await input.EvaluateAsync<string>(@"el => {

                            const label = document.querySelector(`label[for='${el.id}']`) || el.closest('label') || el.closest('.ia-Questions-item, .ia-QuestionItem, div[class*=""question"" i], fieldset');

                            return label ? label.innerText : (el.getAttribute('aria-label') || el.placeholder || '');

                        }");

                        string qNorm = NormalizeQuestionText(question);



                        string answer = "";

                        if (qNorm.Contains("c#") || qNorm.Contains("csharp")) answer = profile.TempoExperienciaAnos.CSharp.ToString();

                        else if (qNorm.Contains(".net") || qNorm.Contains("dotnet")) answer = profile.TempoExperienciaAnos.DotNet.ToString();

                        else if (qNorm.Contains("sql server") || qNorm.Contains("sqlserver")) answer = profile.TempoExperienciaAnos.SQLServer.ToString();

                        else if (qNorm.Contains("mysql")) answer = profile.TempoExperienciaAnos.MySQL.ToString();

                        else if (qNorm.Contains("react")) answer = profile.TempoExperienciaAnos.React.ToString();

                        else if (qNorm.Contains("angular")) answer = profile.TempoExperienciaAnos.Angular.ToString();

                        else if (qNorm.Contains("docker")) answer = profile.TempoExperienciaAnos.Docker.ToString();

                        else if (qNorm.Contains("salari") || qNorm.Contains("pretens") || qNorm.Contains("remunerac")) answer = profile.Expectativas.PretensaoSalarialCLT;

                        else if (qNorm.Contains("cidade") || qNorm.Contains("mora") || qNorm.Contains("reside")) answer = $"{profile.DadosPessoais.Cidade}, {profile.DadosPessoais.Estado}";

                        else if (qNorm.Contains("aviso") || qNorm.Contains("disponibilidade") || qNorm.Contains("inicio")) answer = profile.Expectativas.DisponibilidadeInicio;

                        else if (qNorm.Contains("linkedin")) answer = profile.DadosPessoais.LinkedIn;

                        else if (qNorm.Contains("nasc") || qNorm.Contains("birth") || qNorm.Contains("aniversario")) answer = "28/07/2002";

                        else if (qNorm.Contains("data") || qNorm.Contains("date")) answer = DateTime.Now.AddDays(1).ToString("dd/MM/yyyy");

                        else if (qNorm.Contains("ano") || qNorm.Contains("experienc") || inputType == "number") answer = profile.TempoExperienciaAnos.CSharp.ToString();



                        if (string.IsNullOrEmpty(answer) && _deepSeekService.IsConfigured)

                        {

                            try

                            {

                                answer = await _deepSeekService.AnswerFormQuestionAsync(question, inputType, job.Title, profile, msg => AddLog(msg), ct) ?? "";

                            }

                            catch { }

                        }



                        if (string.IsNullOrEmpty(answer))

                        {

                            answer = (inputType == "number" || qNorm.Contains("quant") || qNorm.Contains("num")) ? profile.TempoExperienciaAnos.CSharp.ToString() : "Sim";

                        }



                        AddLog($"   🤖 [PERGUNTA INDEED] '{question.Substring(0, Math.Min(question.Length, 35))}' -> '{answer}'");

                        await HumanTypeAsync(input, answer, ct);

                        await Task.Delay(300, ct);

                    }

                }

                catch { }



                // d.1) Tratamento Especial para Seletores de Data / DatePicker do Indeed

                try

                {

                    var dateInputs = await FormLocator("input[type='date']:visible, input[placeholder*='DD/MM' i]:visible, input[placeholder*='AAAA' i]:visible, input[aria-label*='data' i]:visible, input[aria-label*='date' i]:visible").AllAsync();

                    foreach (var dInput in dateInputs)

                    {

                        ct.ThrowIfCancellationRequested();

                        string currentVal = await dInput.InputValueAsync();

                        if (!string.IsNullOrWhiteSpace(currentVal)) continue;



                        string dQuestion = await dInput.EvaluateAsync<string>(@"el => {

                            const label = document.querySelector(`label[for='${el.id}']`) || el.closest('label') || el.closest('.ia-Questions-item, .ia-QuestionItem, div[class*=""question"" i], fieldset');

                            return label ? label.innerText : (el.getAttribute('aria-label') || el.placeholder || '');

                        }");

                        string dNorm = NormalizeQuestionText(dQuestion);

                        string dateAnswer = (dNorm.Contains("nasc") || dNorm.Contains("birth") || dNorm.Contains("aniversario")) ? "28/07/2002" : DateTime.Now.AddDays(1).ToString("dd/MM/yyyy");



                        AddLog($"   📅 [DATA INDEED] Preenchendo data '{dQuestion.Substring(0, Math.Min(dQuestion.Length, 35))}' -> '{dateAnswer}'");

                        await dInput.FillAsync(dateAnswer);

                        await dInput.DispatchEventAsync("change");

                        await dInput.DispatchEventAsync("blur");

                        await Task.Delay(300, ct);

                    }



                    // Clicar em seletores de calendário caso ainda não preenchidos

                    var dateButtons = await FormLocator("button:has-text('seletor de data'), button[aria-label*='seletor de data' i], button[aria-label*='date picker' i]").AllAsync();

                    foreach (var dBtn in dateButtons)

                    {

                        ct.ThrowIfCancellationRequested();

                        bool inputFilled = await dBtn.EvaluateAsync<bool>(@"btn => {

                            const container = btn.closest('div, fieldset, .ia-DatePicker') || btn.parentElement;

                            if (!container) return false;

                            const inp = container.querySelector('input');

                            return inp && inp.value && inp.value.trim().length > 0;

                        }");



                        if (!inputFilled)

                        {

                            await dBtn.ClickAsync();

                            await Task.Delay(500, ct);

                            bool dayClicked = await applyTargetPage.EvaluateAsync<bool>(@"() => {

                                const todayBtn = document.querySelector('button[aria-current=""date""], button[class*=""today"" i], td[class*=""today"" i] button, button[aria-selected=""true""], button.ia-Calendar-day:not([disabled])');

                                if (todayBtn) { todayBtn.click(); return true; }

                                const anyDay = Array.from(document.querySelectorAll('button[class*=""day"" i], button[data-day], td button:not([disabled])')).find(b => b.offsetParent !== null);

                                if (anyDay) { anyDay.click(); return true; }

                                return false;

                            }");

                            if (dayClicked)

                            {

                                AddLog("   📅 [CALENDÁRIO INDEED] Data selecionada no seletor interativo!");

                                await Task.Delay(400, ct);

                            }

                        }

                    }

                }

                catch { }



                // d.2) Checkboxes de consentimento / termos obrigatórios

                try

                {

                    var checkboxes = await FormLocator("input[type='checkbox']:visible:not(:checked)").AllAsync();

                    foreach (var cb in checkboxes)

                    {

                        ct.ThrowIfCancellationRequested();

                        string cbText = NormalizeQuestionText(await cb.EvaluateAsync<string>("el => el.closest('label, div')?.innerText || el.getAttribute('aria-label') || ''"));

                        if (cbText.Contains("concord") || cbText.Contains("declar") || cbText.Contains("aceit") || 

                            cbText.Contains("ciente") || cbText.Contains("termos") || cbText.Contains("politica") ||

                            cbText.Contains("autoriz") || cbText.Contains("verdadeir") || cbText.Contains("18 anos"))

                        {

                            await cb.CheckAsync();

                            AddLog($"   ☑️ [CHECKBOX INDEED] '{cbText.Substring(0, Math.Min(cbText.Length, 35))}' marcado.");

                            await Task.Delay(200, ct);

                        }

                    }

                }

                catch { }



                // e) Opções Rádio (Sim/Não)

                try

                {

                    var radioGroups = await FormLocator("fieldset, div[role='radiogroup']").AllAsync();

                    foreach (var group in radioGroups)

                    {

                        ct.ThrowIfCancellationRequested();

                        string groupText = NormalizeQuestionText(await group.InnerTextAsync());



                        bool shouldBeNo = groupText.Contains("visto") || groupText.Contains("patrocinio") || 

                                          groupText.Contains("sponsor") || groupText.Contains("sponsorship") || groupText.Contains("visa") ||

                                          groupText.Contains("deficiencia") || groupText.Contains("disability") || groupText.Contains("laudo") ||

                                          groupText.Contains("antecedente") || groupText.Contains("criminal");



                        string targetOption = shouldBeNo ? "Não" : "Sim";

                        var targetRadio = group.Locator($"label:has-text('{targetOption}'), input[value*='{(shouldBeNo ? "0" : "1")}'], input[value*='{(shouldBeNo ? "No" : "Yes")}'], input[value*='{(shouldBeNo ? "false" : "true")}']").First;

                        if (await targetRadio.CountAsync() > 0)

                        {

                            try

                            {

                                await targetRadio.ClickAsync();

                                AddLog($"   🔘 [RÁDIO INDEED] '{targetOption}' selecionado para '{groupText.Substring(0, Math.Min(groupText.Length, 35))}'");

                            }

                            catch { }

                        }

                    }

                }

                catch { }



                // f) Dropdowns / Selects

                try

                {

                    var selects = await FormLocator("select:visible").AllAsync();

                    foreach (var select in selects)

                    {

                        ct.ThrowIfCancellationRequested();

                        string selText = NormalizeQuestionText(await select.EvaluateAsync<string>("el => el.closest('label, .ia-Questions-item, fieldset')?.innerText || ''"));

                        var optionsList = await select.Locator("option").AllInnerTextsAsync();

                        string? pickedOption = null;

                        if (selText.Contains("ingles") || selText.Contains("english"))

                        {

                            pickedOption = optionsList.FirstOrDefault(o => o.Contains("Intermedi") || o.Contains("Avanç") || o.Contains("Fluente") || o.Contains("Profissional"));

                        }

                        if (pickedOption == null)

                        {

                            pickedOption = optionsList.FirstOrDefault(o => o.Equals("Sim", StringComparison.OrdinalIgnoreCase) || o.Equals("Yes", StringComparison.OrdinalIgnoreCase));

                        }

                        if (pickedOption == null && optionsList.Count > 1)

                        {

                            pickedOption = optionsList.Skip(1).FirstOrDefault();

                        }



                        if (pickedOption != null)

                        {

                            try

                            {

                                await select.SelectOptionAsync(new[] { new SelectOptionValue { Label = pickedOption } });

                                AddLog($"   🔽 [DROPDOWN INDEED] '{pickedOption}' selecionado.");

                            }

                            catch { }

                        }

                    }

                }

                catch { }



                // g) Botão de Submissão Final

                string submitSelectors = "button[data-testid='submit-button'], button[data-testid='ia-submitButton'], button:has-text('Enviar candidatura'):visible, button:has-text('Enviar sua candidatura'):visible, button:has-text('Submit your application'):visible, button:has-text('Submit application'):visible, button:has-text('Finalizar candidatura'):visible";

                var submitBtn = FormLocator(submitSelectors).First;

                if (await submitBtn.CountAsync() == 0 && applyFrame != null)

                {

                    submitBtn = applyTargetPage.Locator(submitSelectors).First;

                }



                if (await submitBtn.CountAsync() > 0 && await submitBtn.IsVisibleAsync())

                {

                    // VERIFICAÇÃO CRÍTICA DE CURRÍCULO NA TELA DE REVISÃO (review-module)

                    if (!cvVerified && File.Exists(cvFullPath) && cvEditAttempts < 2)

                    {

                        string targetBaseName = Path.GetFileNameWithoutExtension(cvFileName).ToLowerInvariant();

                        string stackKey = detectedStack.ToLowerInvariant().Replace("dotnet_", "").Replace("fullstack_net_", "");



                        string resumeReviewInfo = await applyTargetPage.EvaluateAsync<string>(@"() => {

                            const containers = Array.from(document.querySelectorAll('section, div[data-testid*=""review"" i], div.ia-ReviewSection, div[class*=""section"" i], div[class*=""Card"" i], div[class*=""item"" i]'));

                            for (const c of containers) {

                                const t = (c.innerText || '').toLowerCase();

                                if (t.includes('currículo') || t.includes('curriculo') || t.includes('resume')) {

                                    return t;

                                }

                            }

                            return '';

                        }");



                        bool isGeneric = resumeReviewInfo.Contains("2026.pdf") || resumeReviewInfo.Contains("cv 2026") || (!resumeReviewInfo.Contains(".docx") && !resumeReviewInfo.Contains("angular") && !resumeReviewInfo.Contains("react") && !resumeReviewInfo.Contains("backend"));

                        bool isMatch = !isGeneric && (resumeReviewInfo.Contains(targetBaseName) || 

                                       (resumeReviewInfo.Contains(stackKey) && (detectedLang != "EN" || resumeReviewInfo.Contains("en"))));



                        if (isMatch && !string.IsNullOrWhiteSpace(resumeReviewInfo))

                        {

                            AddLog($"✅ [INDEED CV CONFIRMADO] Currículo '{cvFileName}' da pastinha validado com sucesso na tela de revisão!");

                            cvVerified = true;

                        }

                        else

                        {

                            cvEditAttempts++;

                            if (isGeneric)

                            {

                                AddLog($"🛡️ [CV GENÉRICO DETECTADO] O Indeed carregou o currículo pré-definido genérico ('Bruno Nascimento CV 2026.pdf').");

                                AddLog($"   👉 Rejeitando CV genérico e acionando 'Editar' para carregar '{cvFileName}' da sua pasta local...");

                            }

                            else

                            {

                                AddLog($"🔄 [TROCA DE CV NA REVISÃO] O currículo na tela de revisão não confere com '{cvFileName}'.");

                                AddLog($"   👉 Acionando 'Editar' no bloco de currículo para selecionar o CV correto...");

                            }



                            bool editClicked = await applyTargetPage.EvaluateAsync<bool>(@"() => {

                                const containers = Array.from(document.querySelectorAll('section, div[data-testid*=""review"" i], div.ia-ReviewSection, div[class*=""section"" i], div[class*=""Card"" i], div[class*=""item"" i]'));

                                for (const c of containers) {

                                    const t = (c.innerText || '').toLowerCase();

                                    if (t.includes('currículo') || t.includes('curriculo') || t.includes('resume')) {

                                        const btn = c.querySelector('button, a, [role=""button""]');

                                        if (btn && btn.offsetParent !== null) {

                                            btn.scrollIntoView({ behavior: 'instant', block: 'center' });

                                            btn.click();

                                            return true;

                                        }

                                    }

                                }

                                const resumeBtn = document.querySelector('button[aria-label*=""currículo"" i], button[aria-label*=""resume"" i], a[href*=""resume""], button[data-testid*=""resume"" i]');

                                if (resumeBtn) {

                                    resumeBtn.click();

                                    return true;

                                }

                                return false;

                            }");



                            if (editClicked)

                            {

                                AddLog("   ↪️ [REDIRECIONAMENTO] Tela de seleção de currículo aberta. Processando troca...");

                                cvHandled = false;

                                await Task.Delay(2500, ct);

                                continue;

                            }

                            else

                            {

                                if (isGeneric)

                                {

                                    AddLog("🛑 [SEGURANÇA ATIVADA] O currículo genérico ('2026.pdf') ainda está selecionado e o botão 'Editar' não pôde ser acionado. Candidatura mantida em 'Requer Revisão' para segurança.");

                                    return new EasyApplyResult(false, cvFileName, cvFullPath, detectedStack, detectedLang, enScore, ptScore);

                                }

                                AddLog("   ⚠️ Botão 'Editar' de currículo não localizado. Prosseguindo com envio.");

                                cvVerified = true;

                            }

                        }

                    }



                    AddLog("🚀 [SUBMISSÃO FINAL INDEED] Clicando em 'Enviar candidatura'...");

                    await submitBtn.ClickAsync();

                    await Task.Delay(4000, ct);



                    bool isConfirmed = applyTargetPage.Url.Contains("confirmation") || 

                                       applyTargetPage.Url.Contains("post-apply") || 

                                       (await FormLocator("div:has-text('Sua candidatura foi enviada'), div:has-text('Candidatura enviada'), div:has-text('Your application was submitted'), div:has-text('Application submitted')").CountAsync()) > 0;



                    if (isConfirmed || !applyTargetPage.Url.Contains("/apply/"))

                    {

                        AddLog("🎉 [CANDIDATURA ENVIADA] Candidatura confirmada e submetida com sucesso no Indeed!");

                        isSuccess = true;

                        break;

                    }

                }



                // h) Botão de Avanço / Continuar

                string nextSelectors = "button[data-testid='continue-button'], button[data-testid='ia-continueButton'], button[data-testid='review-button'], button[data-testid='ia-reviewButton'], button.ia-Navigation-button, button.ia-continueButton, button:has-text('Continuar'):visible, button:has-text('Avançar'):visible, button:has-text('Próximo'):visible, button:has-text('Prosseguir'):visible, button:has-text('Salvar e continuar'):visible, button:has-text('Revisar candidatura'):visible, button:has-text('Revisar sua candidatura'):visible, button:has-text('Review your application'):visible, button:has-text('Next'):visible, button:has-text('Continue'):visible";

                var nextBtn = FormLocator(nextSelectors).First;

                if (await nextBtn.CountAsync() == 0 && applyFrame != null)

                {

                    nextBtn = applyTargetPage.Locator(nextSelectors).First;

                }



                if (await nextBtn.CountAsync() > 0 && await nextBtn.IsVisibleAsync())

                {

                    string nextTxt = (await nextBtn.InnerTextAsync()).Trim();

                    AddLog($"➡️ [ETAPA {step}] Clicando em '{nextTxt}' para avançar...");

                    try { await nextBtn.ScrollIntoViewIfNeededAsync(); } catch { }

                    await nextBtn.ClickAsync();

                    await Task.Delay(2500, ct);

                }

                else

                {

                    // Fallback: tentar acionar o botão de avançar via DOM direto

                    bool advancedViaDom = await applyTargetPage.EvaluateAsync<bool>(@"() => {

                        const btns = Array.from(document.querySelectorAll('button, a[role=""button""], input[type=""submit""]'));

                        const next = btns.find(b => {

                            const t = (b.innerText || '').toLowerCase().trim();

                            const aria = (b.getAttribute('aria-label') || '').toLowerCase().trim();

                            const testId = (b.getAttribute('data-testid') || '').toLowerCase().trim();

                            return (t.includes('continuar') || t.includes('avançar') || t.includes('próximo') || 

                                    t.includes('salvar e continuar') || t.includes('revisar') || t.includes('review') || 

                                    t.includes('continue') || t.includes('next') || testId.includes('continue') || 

                                    testId.includes('review')) && !b.disabled && b.offsetParent !== null;

                        });

                        if (next) {

                            next.scrollIntoView({ behavior: 'instant', block: 'center' });

                            next.click();

                            return true;

                        }

                        return false;

                    }");

                    if (advancedViaDom)

                    {

                        AddLog($"➡️ [ETAPA {step}] Botão de avançar acionado via DOM Fallback!");

                        await Task.Delay(2500, ct);

                    }



                    try

                    {

                        var visibleButtons = await applyTargetPage.EvaluateAsync<string[]>(@"() => {

                            return Array.from(document.querySelectorAll('button, a[role=""button""], input[type=""submit""]'))

                                .filter(el => el.offsetParent !== null)

                                .map(el => (el.innerText || el.getAttribute('aria-label') || el.value || el.id || el.className).trim())

                                .filter(t => t.length > 0)

                                .slice(0, 6);

                        }");

                        if (visibleButtons != null && visibleButtons.Length > 0)

                        {

                            AddLog($"   🔍 [BOTÕES VISÍVEIS] {string.Join(" | ", visibleButtons)}");

                        }

                    }

                    catch { }



                    AddLog($"⏳ [AGUARDANDO FORMULÁRIO] Verificando estado da candidatura...");

                    await Task.Delay(2000, ct);

                }

            }

        }

        catch (OperationCanceledException)

        {

            throw;

        }

        catch (Exception ex)

        {

            AddLog($"[AVISO FORMULÁRIO INDEED] {ex.Message}");

        }

        finally

        {

            if (popup != null && !popup.IsClosed)

            {

                try { await popup.CloseAsync(); } catch { }

            }

        }



        return new EasyApplyResult(isSuccess, cvFileName, cvFullPath, detectedStack, detectedLang, enScore, ptScore);



    }







    private static List<ScrapedJob> GetVerifiedRealJobs(string platform)



    {



        if (platform == "Indeed")



        {



            return new List<ScrapedJob>



            {



                new("IND-PLENO-01", "Desenvolvedor Full Stack .NET Core / React (Pleno)", "SiDi Tecnologia", "Remoto - Brasil", "https://br.indeed.com/q-desenvolvedor-.net-react-l-remoto-vagas.html", "Oportunidade para nível pleno atuar no desenvolvimento de produtos corporativos com C#, ASP.NET Core e React Hooks. Requisitos: experiência com C#, SQL Server e React. Atuação 100% remota com benefícios completos.", true),



                new("IND-PLENO-02", "Desenvolvedor Full Stack C# e Angular (Pleno)", "Viceri SEIDOR", "Remoto - Brasil", "https://br.indeed.com/q-desenvolvedor-.net-angular-l-remoto-vagas.html", "Modernização de sistemas corporativos em .NET 8 e interfaces em Angular para desenvolvedor pleno. Requisitos: experiência com C#, Angular e SQL Server.", true),



                new("IND-PLENO-03", "Desenvolvedor Back-End .NET Pleno", "Stefanini Brasil", "Remoto - Brasil", "https://br.indeed.com/q-desenvolvedor-.net-c%23-l-remoto-vagas.html", "APIs RESTful em C#, SQL Server e Entity Framework Core para nível pleno. Requisitos: experiência em microsserviços e bancos relacionais.", true)



            };



        }







        // LinkedIn Real Jobs (Filtrados Pleno / Júnior com Easy Apply)



        return new List<ScrapedJob>



        {



            new("4454546585", "Full Stack Software Engineer", "Cascade Financial Services", "Remoto - Brasil", "https://www.linkedin.com/jobs/view/4454546585/", "We are looking for a talented Full Stack Software Engineer to build modern solutions with .NET Core, C# and React. Responsibilities include building scalable web APIs and React frontends. Requirements: 3+ years experience with C# and React. Remote position with great team culture and benefits.", true),



            new("4178923412", "Desenvolvedor Full Stack (.NET / Angular) - Pleno", "GFT Technologies", "Remoto - Brasil", "https://www.linkedin.com/jobs/view/4178923412/", "Estamos buscando Desenvolvedor Full Stack Pleno com C#, .NET 8, Angular e SQL Server. Requisitos: experiência em desenvolvimento de aplicações web modernas e APIs corporativas.", true),



            new("4178923413", "Desenvolvedor .NET / C# Pleno (Back-End)", "Stone Co.", "Remoto - Brasil", "https://www.linkedin.com/jobs/view/4178923413/", "Engenharia de software com foco em APIs resilientes de alta performance em C# para desenvolvedor pleno. Requisitos: experiência sólida em C#, microsserviços, RabbitMQ e SQL Server.", true)



        };



    }







    private async Task HumanTypeAsync(ILocator input, string text, CancellationToken ct)



    {



        try



        {



            await input.ScrollIntoViewIfNeededAsync();



            await input.ClickAsync();



            await Task.Delay(Random.Shared.Next(120, 260), ct);



            await input.FillAsync(""); // limpa o campo



            await Task.Delay(Random.Shared.Next(60, 150), ct);







            // Para respostas curtas (números, pretensão, telefone), digita caractere a caractere com cadência humana



            if (text.Length <= 30)



            {



                foreach (char c in text)



                {



                    ct.ThrowIfCancellationRequested();



                    await input.PressSequentiallyAsync(c.ToString(), new() { Delay = Random.Shared.Next(40, 95) });



                }



            }



            else



            {



                // Para textos maiores (URLs, descrições), preenche e despacha eventos naturais



                await input.FillAsync(text);



                await input.DispatchEventAsync("input");



                await input.DispatchEventAsync("change");



            }







            await Task.Delay(Random.Shared.Next(80, 200), ct);



        }



        catch



        {



            await input.FillAsync(text);



        }



    }







    private record ScrapedJob(string Id, string Title, string Company, string Location, string Url, string Desc, bool IsEasyApply);



}



