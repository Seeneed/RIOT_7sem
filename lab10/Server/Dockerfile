FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Shared/Shared.csproj Shared/
COPY Server/Server.csproj Server/

RUN dotnet restore Server/Server.csproj

COPY Shared/ Shared/
COPY Server/ Server/

WORKDIR /src/Server
RUN dotnet publish Server.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 5000

ENV ASPNETCORE_URLS=http://+:5000
ENV ASPNETCORE_ENVIRONMENT=Production

ENTRYPOINT ["dotnet", "Server.dll"]