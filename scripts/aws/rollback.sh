#!/usr/bin/env bash

set -euo pipefail

AWS_REGION="${AWS_REGION:-us-east-1}"
LAMBDA_VERSION="${1:-}"

fail() {
  printf 'Error: %s\n' "$1" >&2
  exit 1
}

[[ "$LAMBDA_VERSION" =~ ^[1-9][0-9]*$ ]] ||
  fail "usage: $0 <published-version>"

command -v aws >/dev/null 2>&1 ||
  fail "required command not found: aws"

confirmation="${ROLLBACK_CONFIRMATION:-}"
[[ "$confirmation" == "ROLLBACK" ]] ||
  fail "set ROLLBACK_CONFIRMATION=ROLLBACK to confirm alias rollback"

if [[ -n "${EXPECTED_AWS_ACCOUNT_ID:-}" ]]; then
  account_id="$(aws sts get-caller-identity --region "$AWS_REGION" --query Account --output text)"
  [[ "$EXPECTED_AWS_ACCOUNT_ID" == "$account_id" ]] ||
    fail "active account $account_id does not match EXPECTED_AWS_ACCOUNT_ID"
fi

for function_group in auth url-management redirect; do
  function_name="url-shortener-prod-$function_group"

  aws lambda get-function \
    --function-name "$function_name" \
    --qualifier "$LAMBDA_VERSION" \
    --region "$AWS_REGION" >/dev/null

  aws lambda update-alias \
    --function-name "$function_name" \
    --name live \
    --function-version "$LAMBDA_VERSION" \
    --region "$AWS_REGION" >/dev/null

  printf 'Rolled back %s live alias to version %s\n' "$function_name" "$LAMBDA_VERSION"
done
