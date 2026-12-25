# Сервер Свердловска-20 из готовой папки, без сборки. Запускается из этой папки:
#   docker compose up -d --build
FROM mcr.microsoft.com/dotnet/runtime:8.0
WORKDIR /app
COPY app/ ./
# Игроки лежат в томе /data, программа работает без прав администратора
RUN mkdir -p /data && chown "$APP_UID" /data
ENV S20_PORT=7979 S20_SAVES=/data
VOLUME /data
USER $APP_UID
EXPOSE 7979/tcp 7979/udp
HEALTHCHECK --interval=60s --timeout=10s --start-period=10s CMD ["dotnet", "sverdlovsk20-server.dll", "--check"]
ENTRYPOINT ["dotnet", "sverdlovsk20-server.dll"]
