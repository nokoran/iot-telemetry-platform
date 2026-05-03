FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["src/IoTPlatform.Shared/IoTPlatform.Shared.csproj",      "src/IoTPlatform.Shared/"]
COPY ["src/IoTPlatform.Persistence/IoTPlatform.Persistence.csproj", "src/IoTPlatform.Persistence/"]
COPY ["Directory.Packages.props", "Directory.Build.props", "./"]
RUN dotnet restore "src/IoTPlatform.Persistence/IoTPlatform.Persistence.csproj"
COPY . .
RUN dotnet publish "src/IoTPlatform.Persistence/IoTPlatform.Persistence.csproj" \
    -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "IoTPlatform.Persistence.dll"]
