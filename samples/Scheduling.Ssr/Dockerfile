# Built by .github/workflows/container-ssr.yml from the published server, which has the browser app in it.
# This base has no shell and no package manager, and runs as user 1654.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY publish .
ENTRYPOINT ["dotnet", "Ssr.Server.dll"]
