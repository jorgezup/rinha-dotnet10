#!/usr/bin/env sh
set -eu

REGISTRY="${REGISTRY:-ghcr.io/jorgezup}"
TAG="${TAG:-latest}"
PLATFORM="${PLATFORM:-linux/amd64}"

docker buildx build \
  --platform "$PLATFORM" \
  --push \
  -t "$REGISTRY/rinha-dotnet10-api:$TAG" \
  -f rinha-dotnet10/Dockerfile.api \
  rinha-dotnet10

docker buildx build \
  --platform "$PLATFORM" \
  --push \
  -t "$REGISTRY/rinha-dotnet10-vector-search:$TAG" \
  -f rinha-dotnet10/Dockerfile.vector-search \
  .
