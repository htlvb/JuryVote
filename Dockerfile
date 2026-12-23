FROM node:24-alpine AS frontend
WORKDIR /src/frontend
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ ./
RUN npx vite build --outDir /out/wwwroot

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY src/ src/
RUN dotnet publish src/JuryVote.Api -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=backend /out ./
COPY --from=frontend /out/wwwroot ./wwwroot
ENV ASPNETCORE_URLS=http://+:8080 \
    ConnectionStrings__JuryVote="Data Source=/data/juryvote.db" \
    DataProtection__KeysPath=/data/keys
RUN mkdir /data && chown app /data
VOLUME /data
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "JuryVote.Api.dll"]
