#!/usr/bin/env bash

set -euo pipefail

: "${URLS_TABLE:?Set URLS_TABLE to the DynamoDB URLs table name}"
: "${AWS_REGION:?Set AWS_REGION to the DynamoDB table region}"

if ! command -v aws >/dev/null 2>&1 || ! command -v jq >/dev/null 2>&1; then
  echo "Error: this migration requires aws and jq." >&2
  exit 1
fi

if ! table_description="$(aws dynamodb describe-table \
  --table-name "$URLS_TABLE" \
  --region "$AWS_REGION" \
  --output json 2>&1)"; then
  if [[ "$table_description" == *ResourceNotFoundException* ]]; then
    echo "Table $URLS_TABLE does not exist; there are no legacy items to migrate."
    exit 0
  fi

  printf 'Error describing table %s: %s\n' "$URLS_TABLE" "$table_description" >&2
  exit 1
fi

index_status="$(jq -r '.Table.GlobalSecondaryIndexes[]? | select(.IndexName == "UserIdIndex") | .IndexStatus' <<< "$table_description")"
if [[ "$index_status" == "ACTIVE" ]]; then
  echo "UserIdIndex is active; no legacy key cleanup is needed."
  exit 0
fi

echo "Finding legacy URL items with an empty UserId before UserIdIndex is created..."
scan_result="$(aws dynamodb scan \
  --table-name "$URLS_TABLE" \
  --region "$AWS_REGION" \
  --filter-expression 'UserId = :empty' \
  --expression-attribute-values '{":empty":{"S":""}}' \
  --projection-expression ShortCode \
  --output json)"
mapfile -t short_codes < <(jq -r '.Items[]?.ShortCode.S // empty' <<< "$scan_result")

if [[ "${#short_codes[@]}" -eq 0 ]]; then
  echo "No legacy empty UserId values found."
  exit 0
fi

for short_code in "${short_codes[@]}"; do
  key="$(jq -cn --arg short_code "$short_code" '{ShortCode: {S: $short_code}}')"
  aws dynamodb update-item \
    --table-name "$URLS_TABLE" \
    --region "$AWS_REGION" \
    --key "$key" \
    --update-expression 'REMOVE UserId' \
    >/dev/null
done

printf 'Removed empty UserId from %s legacy URL item(s).\n' "${#short_codes[@]}"
