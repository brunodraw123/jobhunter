$payload = @{
    platform        = "LinkedIn"
    scope           = "All"
    datePosted      = "all"
    targetStack     = "Auto"
    maxApplications = 1
    mode            = "Apply"
    customQuery     = '("Full Stack" OR "FullStack" OR "Full-Stack" OR "Desenvolvedor Full Stack") AND (React OR Angular) AND (.NET OR "C#" OR "ASP.NET" OR "ASP.NET Core" OR "Dotnet" OR ".NET Core") AND (Remoto OR Remote OR "Home Office" OR Campinas) NOT (Júnior OR Junior OR Estágio OR Estagiário OR Trainee OR Aprendiz OR Intern OR Python OR Java OR PHP OR Ruby OR "React Native" OR "Vue.js" OR Hired OR Consultoria)'
} | ConvertTo-Json

$response = Invoke-RestMethod -Uri 'http://localhost:5000/api/hunt/start' -Method Post -ContentType 'application/json' -Body $payload
$response | ConvertTo-Json
