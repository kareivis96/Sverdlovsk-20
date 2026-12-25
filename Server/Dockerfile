# Сервер Свердловска-20 из исходников. Собирается из корня проекта:
#   docker compose up -d --build
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY Server/Sverdlovsk20.Server.csproj Server/
RUN dotnet restore Server/Sverdlovsk20.Server.csproj -p:UseAppHost=false
COPY Server/Program.cs Server/
COPY Assets/Scripts/Sim/ Assets/Scripts/Sim/
COPY Assets/Resources/data.json Assets/Resources/
RUN dotnet publish Server/Sverdlovsk20.Server.csproj -c Release --no-restore -p:UseAppHost=false -o /app

FROM mcr.microsoft.com/dotnet/runtime:8.0
WORKDIR /app
COPY --from=build /app/ ./
# Игроки лежат в томе /data, программа работает без прав администратора
RUN mkdir -p /data && chown "$APP_UID" /data
ENV S20_PORT=7979 S20_SAVES=/data
VOLUME /data
USER $APP_UID
EXPOSE 7979/tcp 7979/udp
HEALTHCHECK --interval=60s --timeout=10s --start-period=10s CMD ["dotnet", "sverdlovsk20-server.dll", "--check"]
ENTRYPOINT ["dotnet", "sverdlovsk20-server.dll"]
