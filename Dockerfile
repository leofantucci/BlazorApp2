
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY . .

RUN dotnet restore BlazorApp2/BlazorApp2.csproj

RUN dotnet publish BlazorApp2/BlazorApp2.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final

WORKDIR /app

RUN apt-get update && \
    apt-get install -y --no-install-recommends libgssapi-krb5-2 && \
    rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

RUN mkdir -p /app/wwwroot/uploads/produtos && \
    chown -R app:app /app/wwwroot/uploads

ENV ASPNETCORE_URLS=http://0.0.0.0:10000

EXPOSE 10000

USER app

ENTRYPOINT ["/bin/sh", "-c", "export ASPNETCORE_URLS=\"http://0.0.0.0:${PORT:-10000}\"; exec dotnet BlazorApp2.dll"]
