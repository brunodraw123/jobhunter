# =============================================================================
# Stage 1: Build & Publish (.NET 8 SDK)
# =============================================================================
FROM mcr.microsoft.com/dotnet/sdk:8.0-noble AS build
WORKDIR /src

# Copia primeiro apenas o .csproj para aproveitar cache de camadas do NuGet
COPY JobHunterApp.csproj ./
RUN dotnet restore JobHunterApp.csproj

# Copia o restante do código-fonte (segredos e PII são excluídos pelo .dockerignore)
COPY . ./
RUN dotnet publish JobHunterApp.csproj -c Release -o /app/publish --no-restore

# =============================================================================
# Stage 2: Runtime (.NET 8 ASP.NET + Playwright Chromium Linux Headless)
# =============================================================================
FROM mcr.microsoft.com/dotnet/aspnet:8.0-noble AS runtime
WORKDIR /app

# Instala utilitários básicos e bibliotecas de sistema exigidas pelo Chromium
RUN apt-get update && apt-get install -y --no-install-recommends \
    ca-certificates \
    curl \
    fonts-liberation \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

# Instala a revisão EXATA do Chromium compatível com o Microsoft.Playwright do projeto
RUN if [ -f ".playwright/node/linux-x64/node" ] && [ -f ".playwright/package/cli.js" ]; then \
        chmod +x .playwright/node/linux-x64/node && \
        .playwright/node/linux-x64/node .playwright/package/cli.js install --with-deps chromium; \
    fi

# Cria pastas de runtime que serão mapeadas por Volumes no docker-compose
RUN mkdir -p /app/CVs /app/wwwroot/logs /app/wwwroot/debug /app/wwwroot/recordings

ENV ASPNETCORE_URLS=http://+:5000
ENV DOTNET_ENVIRONMENT=Production
ENV JobHunter__Headless=true

EXPOSE 5000

ENTRYPOINT ["dotnet", "JobHunterApp.dll"]
