# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props global.json ./
COPY src/PersonalLearning.Api/PersonalLearning.Api.csproj src/PersonalLearning.Api/
COPY src/PersonalLearning.Application/PersonalLearning.Application.csproj src/PersonalLearning.Application/
COPY src/PersonalLearning.Domain/PersonalLearning.Domain.csproj src/PersonalLearning.Domain/
COPY src/PersonalLearning.Infrastructure/PersonalLearning.Infrastructure.csproj src/PersonalLearning.Infrastructure/

RUN dotnet restore src/PersonalLearning.Api/PersonalLearning.Api.csproj

COPY src/ src/

RUN dotnet publish src/PersonalLearning.Api/PersonalLearning.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish ./

USER $APP_UID
EXPOSE 8080

ENTRYPOINT ["dotnet", "PersonalLearning.Api.dll"]
