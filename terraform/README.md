# Terraform Infrastructure for URL Shortener

Infrastructure as Code (Terraform) for deploying the URL Shortener to AWS using a fully serverless architecture.

## Module Structure

```
terraform/
├── providers.tf           # Provider configuration
├── variables.tf           # Root variables
├── main.tf                # Root module composition
├── outputs.tf             # Root outputs
├── modules/
│   ├── iam/               # IAM roles, policies, Secrets Manager
│   ├── dynamodb/          # Separate DynamoDB tables with access-pattern GSIs
│   ├── lambda/            # Domain Lambda functions (shared container image)
│   ├── api-gateway/       # HTTP API Gateway + custom domain
│   ├── waf/               # CloudFront & API Gateway WAF 
│   ├── s3-cloudfront/     # S3 + CloudFront for frontend
│   └── monitoring/        # CloudWatch dashboards, alarms, X-Ray
└── environments/
    └── prod/              # Production AWS environment
```

## Local Development

```bash
# Start all services (LocalStack, API, Frontend)
docker compose up -d

# View logs
docker compose logs -f api
docker compose logs -f frontend
docker compose logs -f localstack

# Run tests
docker compose exec api dotnet test

# Stop and cleanup
docker compose down -v
```

Local development uses Docker Compose + LocalStack. No AWS resources are created.

## Deploy to AWS

See [Infrastructure & Deployment](../docs/02-infrastructure-and-deployment.md) for full prerequisites, bootstrap steps, GitHub OIDC setup, and deployment procedures.

**Manual deployment**
```bash
cd terraform/environments/prod
terraform init
terraform plan -var="lambda_image_uri=<ecr-image-uri>" -out=tfplan
terraform apply tfplan
```

> **WAF is enabled by default** (managed rules + IP rate limiting). Disable with `-var="enable_waf=false"`.

**One-time migration (legacy anonymous URLs)**
```bash
URLS_TABLE=url-shortener-prod-urls \
AWS_REGION=us-east-1 \
bash ../../scripts/migration/migrate-empty-url-user-ids.sh
```

## Validation

```bash
# Format
terraform fmt -recursive

# Validate
terraform validate

# Full repo validation (CI equivalent)
./scripts/validation/validate.sh terraform
```

## Troubleshooting

| Issue | Resolution |
|-------|------------|
| Lambda timeout | Increase `lambda_timeout` variable (max 900s) |
| DynamoDB throttling | Switch to PROVISIONED with autoscaling, or increase RCU/WCU |
| CloudFront cache | `aws cloudfront create-invalidation --distribution-id <ID> --paths "/*"` |
| Terraform state lock | `terraform force-unlock <LOCK_ID>` (confirm no running process first) |

## Useful Commands

```bash
# Show current state
terraform show

# List resources
terraform state list

# Import existing resource
terraform import module.dynamodb.aws_dynamodb_table.users <table-name>

# Refresh state
terraform refresh
```

## References

- [AWS Lambda Container Images](https://docs.aws.amazon.com/lambda/latest/dg/images-create.html)
- [API Gateway HTTP API](https://docs.aws.amazon.com/apigateway/latest/developerguide/http-api.html)
- [DynamoDB Best Practices](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/best-practices.html)
- [Terraform AWS Provider](https://registry.terraform.io/providers/hashicorp/aws/latest/docs)