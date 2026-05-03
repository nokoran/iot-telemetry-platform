FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["src/IoTPlatform.Shared/IoTPlatform.Shared.csproj",  "src/IoTPlatform.Shared/"]
COPY ["src/IoTPlatform.Ingress/IoTPlatform.Ingress.csproj", "src/IoTPlatform.Ingress/"]
COPY ["Directory.Packages.props", "Directory.Build.props", "./"]
RUN dotnet restore "src/IoTPlatform.Ingress/IoTPlatform.Ingress.csproj"
COPY . .
RUN dotnet publish "src/IoTPlatform.Ingress/IoTPlatform.Ingress.csproj" \
    -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
EXPOSE 1883 8080
ENTRYPOINT ["dotnet", "IoTPlatform.Ingress.dll"]
