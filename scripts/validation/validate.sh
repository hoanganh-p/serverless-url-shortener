#!/usr/bin/env bash

set -euo pipefail

ROOT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)"
MODE="${1:-all}"

require_command() {
  if ! command -v "$1" >/dev/null 2>&1; then
    printf 'Error: required command not found: %s\n' "$1" >&2
    exit 1
  fi
}

validate_backend() {
  require_command dotnet
  local solution="$ROOT_DIR/backend/UrlShortener.sln"

  dotnet restore "$solution"
  dotnet build "$solution" --configuration Release --no-restore
  dotnet test "$ROOT_DIR/backend/tests/UrlShortener.UnitTests/UrlShortener.UnitTests.csproj" \
    --configuration Release \
    --no-build \
    --verbosity normal \
    --logger "trx;LogFileName=test-results.trx" \
    --collect "XPlat Code Coverage" \
    --results-directory "$ROOT_DIR/backend/TestResults"
  dotnet publish "$ROOT_DIR/backend/src/UrlShortener.Api/UrlShortener.Api.csproj" \
    --configuration Release \
    --no-restore \
    --output "$ROOT_DIR/backend/publish"
}

validate_frontend() {
  require_command npm

  (
    cd "$ROOT_DIR/frontend"
    npm ci
    npm run lint --if-present
    CI=true npm test -- --watchAll=false --coverage
    npm run build
  )
}

validate_terraform() {
  require_command terraform

  terraform -chdir="$ROOT_DIR/terraform" fmt -check -recursive
  terraform -chdir="$ROOT_DIR/terraform/environments/prod" init \
    -backend=false \
    -lockfile=readonly
  terraform -chdir="$ROOT_DIR/terraform/environments/prod" validate
}

validate_shell_scripts() {
  require_command bash
  bash -n "$ROOT_DIR"/scripts/aws/*.sh \
    "$ROOT_DIR"/scripts/migration/*.sh \
    "$ROOT_DIR"/scripts/validation/*.sh \
    "$ROOT_DIR"/scripts/smoke-test.sh \
    "$ROOT_DIR/localstack-init/init-dynamodb.sh" \
    "$ROOT_DIR/backend/lambda-entrypoint.sh"

  if command -v shellcheck >/dev/null 2>&1; then
    shellcheck "$ROOT_DIR"/scripts/aws/*.sh \
      "$ROOT_DIR"/scripts/migration/*.sh \
      "$ROOT_DIR"/scripts/validation/*.sh \
      "$ROOT_DIR"/scripts/smoke-test.sh \
      "$ROOT_DIR/localstack-init/init-dynamodb.sh" \
      "$ROOT_DIR/backend/lambda-entrypoint.sh"
  fi

  if command -v shfmt >/dev/null 2>&1; then
    shfmt -d "$ROOT_DIR"/scripts/aws/*.sh \
      "$ROOT_DIR"/scripts/migration/*.sh \
      "$ROOT_DIR"/scripts/validation/*.sh \
      "$ROOT_DIR"/scripts/smoke-test.sh \
      "$ROOT_DIR/localstack-init/init-dynamodb.sh" \
      "$ROOT_DIR/backend/lambda-entrypoint.sh"
  fi
}

case "$MODE" in
  backend)
    validate_backend
    ;;
  frontend)
    validate_frontend
    ;;
  terraform)
    validate_terraform
    ;;
  scripts)
    validate_shell_scripts
    ;;
  all)
    validate_backend
    validate_frontend
    validate_terraform
    validate_shell_scripts
    ;;
  -h|--help)
    printf 'Usage: %s [backend|frontend|terraform|scripts|all]\n' "${0##*/}"
    ;;
  *)
    printf 'Error: unknown validation target: %s\n' "$MODE" >&2
    printf 'Usage: %s [backend|frontend|terraform|scripts|all]\n' "${0##*/}" >&2
    exit 2
    ;;
esac
