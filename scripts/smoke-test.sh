#!/usr/bin/env bash

set -euo pipefail

API_BASE_URL="${API_BASE_URL:?Set API_BASE_URL, for example http://localhost:5000}"
FRONTEND_URL="${FRONTEND_URL:?Set FRONTEND_URL, for example http://localhost:3000}"
SMOKE_TEST_ORIGINAL_URL="${SMOKE_TEST_ORIGINAL_URL:-}"

API_BASE_URL="${API_BASE_URL%/}"

for command_name in curl jq; do
  if ! command -v "$command_name" >/dev/null 2>&1; then
    printf 'Error: required command not found: %s\n' "$command_name" >&2
    exit 1
  fi
done

for url in "$API_BASE_URL" "$FRONTEND_URL"; do
  if [[ ! "$url" =~ ^https?://[^[:space:]]+$ ]]; then
    printf 'Error: expected an HTTP(S) URL, got: %s\n' "$url" >&2
    exit 1
  fi
done

echo "Checking API health..."
curl --fail --silent --show-error \
  --connect-timeout 5 --max-time 20 \
  --retry 12 --retry-delay 10 --retry-connrefused \
  "$API_BASE_URL/health" >/dev/null

echo "Checking frontend availability..."
curl --fail --silent --show-error \
  --connect-timeout 5 --max-time 20 \
  --retry 12 --retry-delay 10 --retry-connrefused \
  "$FRONTEND_URL" >/dev/null

echo "Checking URL creation rejects invalid input..."
response="$(curl --silent --show-error \
  --connect-timeout 5 --max-time 20 \
  --header 'Content-Type: application/json' \
  --data '{"originalUrl":"not-a-valid-url"}' \
  --write-out $'\n%{http_code}' \
  "$API_BASE_URL/api/url/create")"
status="${response##*$'\n'}"

if [[ "$status" != "400" ]]; then
  printf 'Error: invalid URL request returned HTTP %s, expected 400.\n' "$status" >&2
  printf 'Response: %s\n' "${response%$'\n'*}" >&2
  exit 1
fi

if [[ -n "$SMOKE_TEST_ORIGINAL_URL" ]]; then
  if [[ ! "$SMOKE_TEST_ORIGINAL_URL" =~ ^https?://[^[:space:]]+$ ]]; then
    echo "Error: SMOKE_TEST_ORIGINAL_URL must be an HTTP(S) URL." >&2
    exit 1
  fi

  echo "Creating a test short URL and verifying its redirect..."
  payload="$(jq -nc --arg url "$SMOKE_TEST_ORIGINAL_URL" '{originalUrl: $url}')"
  response="$(curl --silent --show-error \
    --connect-timeout 5 --max-time 20 \
    --header 'Content-Type: application/json' \
    --data "$payload" \
    --write-out $'\n%{http_code}' \
    "$API_BASE_URL/api/url/create")"
  status="${response##*$'\n'}"
  body="${response%$'\n'*}"

  if [[ "$status" != "201" ]]; then
    printf 'Error: URL creation returned HTTP %s, expected 201.\n' "$status" >&2
    printf 'Response: %s\n' "$body" >&2
    exit 1
  fi

  short_code="$(jq -er '.shortCode | select(type == "string" and length > 0)' <<< "$body")" || {
    echo "Error: create response did not contain a shortCode." >&2
    exit 1
  }

  response="$(curl --silent --show-error \
    --connect-timeout 5 --max-time 20 \
    --dump-header - \
    --output /dev/null \
    --write-out $'\n%{http_code}' \
    "$API_BASE_URL/$short_code")"
  status="${response##*$'\n'}"
  headers="${response%$'\n'*}"
  location="$(awk 'tolower($1) == "location:" { sub(/\r$/, "", $2); print $2; exit }' <<< "$headers")"

  if [[ "$status" != "302" || "$location" != "$SMOKE_TEST_ORIGINAL_URL" ]]; then
    printf 'Error: short URL returned HTTP %s with Location "%s"; expected 302 to "%s".\n' \
      "$status" "$location" "$SMOKE_TEST_ORIGINAL_URL" >&2
    exit 1
  fi

  echo "End-to-end URL flow passed. The created URL remains in the database."
fi

echo "Smoke test passed."
