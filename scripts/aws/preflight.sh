#!/usr/bin/env bash

set -euo pipefail

AWS_REGION="${AWS_REGION:-us-east-1}"

fail() {
  printf 'Error: %s\n' "$1" >&2
  exit 1
}

require_command() {
  command -v "$1" >/dev/null 2>&1 ||
    fail "required command not found: $1"
}

require_command aws

account_id="$(aws sts get-caller-identity \
  --region "$AWS_REGION" \
  --query Account \
  --output text)" ||
  fail "could not identify the active AWS account"

[[ "$account_id" =~ ^[0-9]{12}$ ]] ||
  fail "AWS STS returned an invalid account ID"

if [[ -n "${EXPECTED_AWS_ACCOUNT_ID:-}" ]]; then
  [[ "$EXPECTED_AWS_ACCOUNT_ID" == "$account_id" ]] ||
    fail "active account $account_id does not match EXPECTED_AWS_ACCOUNT_ID"
fi

printf 'Preflight passed: AWS account %s, region %s\n' "$account_id" "$AWS_REGION"
