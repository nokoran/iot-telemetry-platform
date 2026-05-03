FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["src/IoTPlatform.Shared/IoTPlatform.Shared.csproj",   "src/IoTPlatform.Shared/"]
COPY ["src/IoTPlatform.Analyzer/IoTPlatform.Analyzer.csproj", "src/IoTPlatform.Analyzer/"]
COPY ["Directory.Packages.props", "Directory.Build.props", "./"]
RUN dotnet restore "src/IoTPlatform.Analyzer/IoTPlatform.Analyzer.csproj"
COPY . .
RUN dotnet publish "src/IoTPlatform.Analyzer/IoTPlatform.Analyzer.csproj" \
    -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "IoTPlatform.Analyzer.dll"]
