FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json* Directory.Build.props* ./
COPY src/ src/
RUN dotnet publish src/PayLink.MockBillers/PayLink.MockBillers.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
EXPOSE 8081
ENTRYPOINT ["dotnet", "PayLink.MockBillers.dll"]
