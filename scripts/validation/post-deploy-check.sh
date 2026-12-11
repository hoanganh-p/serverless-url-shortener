#!/usr/bin/env bash

set -euo pipefail

AWS_REGION="${AWS_REGION:-us-east-1}"
API_BASE_URL="${API_BASE_URL:?Set API_BASE_URL}"
FRONTEND_URL="${FRONTEND_URL:?Set FRONTEND_URL}"

for command_name in aws curl; do
  if ! command -v "$command_name" >/dev/null 2>&1; then
    printf 'Error: required command not found: %s\n' "$command_name" >&2
    exit 1
  fi
done

for function_group in auth url-management redirect; do
  function_name="url-shortener-prod-$function_group"

  function_state="$(aws lambda get-function \
    --function-name "$function_name" \
    --qualifier live \
    --region "$AWS_REGION" \
    --query 'Configuration.[State,LastUpdateStatus]' \
    --output text)"

  read -r state update_status <<< "$function_state"
  [[ "$state" == "Active" && "$update_status" == "Successful" ]] ||
    { printf 'Error: %s state=%s update=%s\n' "$function_name" "$state" "$update_status" >&2; exit 1; }
done

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
API_BASE_URL="$API_BASE_URL" \
FRONTEND_URL="$FRONTEND_URL" \
  "$SCRIPT_DIR/../smoke-test.sh"

printf 'Post-deployment checks passed in %s\n' "$AWS_REGION"
