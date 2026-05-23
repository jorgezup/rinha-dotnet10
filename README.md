# Rinha de Backend 2026 — .NET 10

Implementação em .NET 10 Native AOT com duas APIs atrás de Nginx e um serviço interno de busca vetorial.

## Validação local

```sh
DOTNET_CLI_HOME=/tmp DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet run --project rinha-dotnet10/tests/RinhaTests/RinhaTests.csproj -c Release --no-restore
DOTNET_CLI_HOME=/tmp DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet build rinha_backend.sln -c Release --no-restore -m:1 -v minimal
```

## Imagens para submissão

As imagens precisam ser públicas e `linux/amd64`.

```sh
REGISTRY=ghcr.io/jorgezup TAG=latest rinha-dotnet10/scripts/push-images.sh
```

Depois de publicar, a branch `submission` deve conter apenas:

- `docker-compose.yml`
- `nginx.conf`
- `info.json`

Esses arquivos já estão preparados em `rinha-dotnet10/submission`.
