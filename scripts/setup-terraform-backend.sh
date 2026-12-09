#!/usr/bin/env bash

set -euo pipefail

AWS_REGION="${AWS_REGION:-ap-southeast-1}"
STATE_BUCKET="${STATE_BUCKET:-url-shortener-terraform-state}"
LOCK_TABLE="${LOCK_TABLE:-terraform-locks}"
PROJECT_NAME="${PROJECT_NAME:-url-shortener}"
ERROR_FILE="$(mktemp)"
trap 'rm -f -- "$ERROR_FILE"' EXIT

fail() {
  printf 'Error: %s\n' "$1" >&2
  exit 1
}

for command_name in aws jq; do
  command -v "$command_name" >/dev/null 2>&1 || fail "required command not found: $command_name"
done

if [[ -z "$AWS_REGION" || -z "$STATE_BUCKET" || -z "$LOCK_TABLE" || -z "$PROJECT_NAME" ]]; then
  fail "AWS_REGION, STATE_BUCKET, LOCK_TABLE, and PROJECT_NAME must not be empty."
fi

ACCOUNT_ID="$(aws sts get-caller-identity \
  --region "$AWS_REGION" \
  --query Account \
  --output text)" || fail "could not identify the active AWS account; check AWS CLI credentials."

if [[ ! "$ACCOUNT_ID" =~ ^[0-9]{12}$ ]]; then
  fail "AWS STS returned an invalid account ID: $ACCOUNT_ID"
fi

if [[ -n "${EXPECTED_AWS_ACCOUNT_ID:-}" ]]; then
  [[ "$EXPECTED_AWS_ACCOUNT_ID" == "$ACCOUNT_ID" ]] ||
    fail "active AWS account $ACCOUNT_ID does not match EXPECTED_AWS_ACCOUNT_ID."
elif [[ -t 0 ]]; then
  read -r -p "Type AWS account ID $ACCOUNT_ID to confirm: " confirmation
  [[ "$confirmation" == "$ACCOUNT_ID" ]] || fail "account confirmation did not match."
else
  fail "set EXPECTED_AWS_ACCOUNT_ID=$ACCOUNT_ID for non-interactive execution."
fi

echo "Using AWS account $ACCOUNT_ID in $AWS_REGION."

if aws s3api head-bucket \
  --bucket "$STATE_BUCKET" \
  --expected-bucket-owner "$ACCOUNT_ID" >/dev/null 2>&1; then
  echo "S3 bucket already exists and is owned by this account: $STATE_BUCKET"
else
  echo "Creating S3 bucket: $STATE_BUCKET"
  if [[ "$AWS_REGION" == "us-east-1" ]]; then
    aws s3api create-bucket --bucket "$STATE_BUCKET" --region "$AWS_REGION"
  else
    aws s3api create-bucket \
      --bucket "$STATE_BUCKET" \
      --region "$AWS_REGION" \
      --create-bucket-configuration "LocationConstraint=$AWS_REGION"
  fi
fi

bucket_region="$(aws s3api get-bucket-location \
  --bucket "$STATE_BUCKET" \
  --expected-bucket-owner "$ACCOUNT_ID" \
  --query LocationConstraint \
  --output text)"
case "$bucket_region" in
  None|null|"") bucket_region="us-east-1" ;;
  EU) bucket_region="eu-west-1" ;;
esac
[[ "$bucket_region" == "$AWS_REGION" ]] ||
  fail "bucket $STATE_BUCKET is in $bucket_region, not requested region $AWS_REGION."

echo "Configuring state bucket security..."
aws s3api put-bucket-versioning \
  --bucket "$STATE_BUCKET" \
  --versioning-configuration Status=Enabled
aws s3api put-bucket-encryption \
  --bucket "$STATE_BUCKET" \
  --server-side-encryption-configuration \
  '{"Rules":[{"ApplyServerSideEncryptionByDefault":{"SSEAlgorithm":"AES256"}}]}'
aws s3api put-public-access-block \
  --bucket "$STATE_BUCKET" \
  --public-access-block-configuration \
  "BlockPublicAcls=true,IgnorePublicAcls=true,BlockPublicPolicy=true,RestrictPublicBuckets=true"

if existing_policy="$(aws s3api get-bucket-policy \
  --bucket "$STATE_BUCKET" \
  --expected-bucket-owner "$ACCOUNT_ID" \
  --query Policy \
  --output text 2>"$ERROR_FILE")"; then
  :
elif grep -q 'NoSuchBucketPolicy' "$ERROR_FILE"; then
  existing_policy='{"Version":"2012-10-17","Statement":[]}'
else
  cat "$ERROR_FILE" >&2
  fail "could not read the existing bucket policy."
fi

https_policy="$(jq --arg bucket "$STATE_BUCKET" '
  .Version = (.Version // "2012-10-17")
  | .Statement = (
      (if (.Statement | type) == "array" then .Statement
       elif .Statement == null then []
       else [.Statement] end)
      | map(select(.Sid != "EnforceHTTPS"))
      + [{
          Sid: "EnforceHTTPS",
          Effect: "Deny",
          Principal: "*",
          Action: "s3:*",
          Resource: ["arn:aws:s3:::\($bucket)", "arn:aws:s3:::\($bucket)/*"],
          Condition: {Bool: {"aws:SecureTransport": "false"}}
        }]
    )
' <<< "$existing_policy")"
aws s3api put-bucket-policy \
  --bucket "$STATE_BUCKET" \
  --expected-bucket-owner "$ACCOUNT_ID" \
  --policy "$https_policy"

if table_description="$(aws dynamodb describe-table \
  --table-name "$LOCK_TABLE" \
  --region "$AWS_REGION" \
  --output json 2>"$ERROR_FILE")"; then
  jq -e '
    any(.Table.KeySchema[]?; .AttributeName == "LockID" and .KeyType == "HASH")
    and any(.Table.AttributeDefinitions[]?; .AttributeName == "LockID" and .AttributeType == "S")
  ' <<< "$table_description" >/dev/null ||
    fail "existing DynamoDB table $LOCK_TABLE does not have the Terraform LockID string key."
  echo "DynamoDB lock table already exists with the expected key: $LOCK_TABLE"
elif grep -q 'ResourceNotFoundException' "$ERROR_FILE"; then
  echo "Creating DynamoDB lock table: $LOCK_TABLE"
  aws dynamodb create-table \
    --table-name "$LOCK_TABLE" \
    --attribute-definitions AttributeName=LockID,AttributeType=S \
    --key-schema AttributeName=LockID,KeyType=HASH \
    --billing-mode PAY_PER_REQUEST \
    --region "$AWS_REGION" \
    --tags "Key=Project,Value=$PROJECT_NAME" "Key=Purpose,Value=terraform-lock"
else
  cat "$ERROR_FILE" >&2
  fail "could not inspect DynamoDB table $LOCK_TABLE."
fi

aws dynamodb wait table-exists --table-name "$LOCK_TABLE" --region "$AWS_REGION"

cat <<EOF

Terraform backend resources are ready.

Backend settings:
  bucket         = "$STATE_BUCKET"
  key            = "<environment>/terraform.tfstate"
  region         = "$AWS_REGION"
  dynamodb_table = "$LOCK_TABLE"
  encrypt        = true

Next: run terraform init in terraform/environments/prod.
EOF
