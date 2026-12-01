FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY AMRTechHub/AMRTechHub.csproj AMRTechHub/
RUN dotnet restore AMRTechHub/AMRTechHub.csproj
COPY AMRTechHub/ AMRTechHub/
RUN dotnet publish AMRTechHub/AMRTechHub.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends tzdata \
    && rm -rf /var/lib/apt/lists/*
ENV TZ=Asia/Manila \
    ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:8080
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
CMD ["sh", "-c", "dotnet AMRTechHub.dll --urls http://0.0.0.0:${PORT:-8080}"]
