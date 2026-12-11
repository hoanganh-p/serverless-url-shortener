#!/usr/bin/env bash

set -euo pipefail

AWS_REGION="${AWS_REGION:-us-east-1}"
S3_BUCKET_NAME="${S3_BUCKET_NAME:?Set S3_BUCKET_NAME}"
CLOUDFRONT_DISTRIBUTION_ID="${CLOUDFRONT_DISTRIBUTION_ID:?Set CLOUDFRONT_DISTRIBUTION_ID}"
FRONTEND_BUILD_DIR="${1:-frontend/build}"

for command_name in aws; do
  if ! command -v "$command_name" >/dev/null 2>&1; then
    printf 'Error: required command not found: %s\n' "$command_name" >&2
    exit 1
  fi
done

[[ -d "$FRONTEND_BUILD_DIR" ]] ||
  { printf 'Error: frontend build directory not found: %s\n' "$FRONTEND_BUILD_DIR" >&2; exit 1; }

bucket_region="$(aws s3api get-bucket-location \
  --bucket "$S3_BUCKET_NAME" \
  --region "$AWS_REGION" \
  --query LocationConstraint \
  --output text)"
case "$bucket_region" in
  None|null|"") bucket_region="us-east-1" ;;
  EU) bucket_region="eu-west-1" ;;
esac
[[ "$bucket_region" == "$AWS_REGION" ]] ||
  { printf 'Error: S3 bucket is in %s, expected %s\n' "$bucket_region" "$AWS_REGION" >&2; exit 1; }

aws s3 sync "$FRONTEND_BUILD_DIR/" "s3://$S3_BUCKET_NAME" \
  --region "$AWS_REGION" \
  --cache-control "public, max-age=31536000, immutable" \
  --exclude "index.html" --exclude "*.json"

aws s3 sync "$FRONTEND_BUILD_DIR/" "s3://$S3_BUCKET_NAME" \
  --region "$AWS_REGION" \
  --cache-control "public, max-age=0, must-revalidate" \
  --exclude "*" --include "index.html" --include "*.json"

invalidation_id="$(aws cloudfront create-invalidation \
  --distribution-id "$CLOUDFRONT_DISTRIBUTION_ID" \
  --paths "/*" \
  --region "$AWS_REGION" \
  --query 'Invalidation.Id' \
  --output text)"

printf 'Frontend deployed to s3://%s\n' "$S3_BUCKET_NAME"
printf 'CloudFront invalidation created: %s\n' "$invalidation_id"
