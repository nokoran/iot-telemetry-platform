FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["src/IoTPlatform.Shared/IoTPlatform.Shared.csproj", "src/IoTPlatform.Shared/"]
COPY ["src/IoTPlatform.Api/IoTPlatform.Api.csproj",        "src/IoTPlatform.Api/"]
COPY ["Directory.Packages.props", "Directory.Build.props", "./"]
RUN dotnet restore "src/IoTPlatform.Api/IoTPlatform.Api.csproj"
COPY . .
RUN dotnet publish "src/IoTPlatform.Api/IoTPlatform.Api.csproj" \
    -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
EXPOSE 8081
ENTRYPOINT ["dotnet", "IoTPlatform.Api.dll"]
