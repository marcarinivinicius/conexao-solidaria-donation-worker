FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY nuget.config .
COPY *.sln .
COPY src/ConexaoSolidaria.DonationWorker/*.csproj src/ConexaoSolidaria.DonationWorker/
RUN --mount=type=secret,id=nuget_token \
    dotnet nuget update source github-conexao-solidaria \
      --username marcarinivinicius \
      --password "$(cat /run/secrets/nuget_token)" \
      --store-password-in-clear-text \
    && dotnet restore src/ConexaoSolidaria.DonationWorker

COPY src/ src/
RUN dotnet publish src/ConexaoSolidaria.DonationWorker -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "ConexaoSolidaria.DonationWorker.dll"]
