# Terraform Infrastructure for URL Shortener

This directory contains the Infrastructure as Code (Terraform) for deploying the URL Shortener application to AWS using a fully serverless architecture.

## Architecture Overview

```
┌─────────────────┐     ┌──────────────────┐     ┌─────────────────┐
│   CloudFront    │────▶│      S3          │     │  Route53 + ACM  │
│   (CDN + OAC)   │     │  (Static Host)   │     │  (Optional DNS) │
└─────────────────┘     └──────────────────┘     └─────────────────┘
                                                           │
                                                           ▼
┌─────────────────┐     ┌──────────────────┐     ┌─────────────────┐
│  API Gateway    │────▶│   Lambda         │────▶│   DynamoDB      │
│  (HTTP API)     │     │  (Container)     │     │  (Users/URLs)   │
└─────────────────┘     └──────────────────┘     └─────────────────┘
                                 │
                                 ▼
                        ┌──────────────────┐
                        │  CloudWatch      │
                        │  (Logs/Metrics/  │
                        │   Alarms/X-Ray)  │
                        └──────────────────┘
```

## Prerequisites

1. **AWS Account** with appropriate permissions
2. **Terraform** >= 1.6.0 installed
3. **AWS CLI and `jq`** installed, with permissions to manage the state backend
4. **Terraform state backend**: AWS CLI credentials with permissions to create/configure the dedicated S3 bucket and DynamoDB lock table. Run `./scripts/setup-terraform-backend.sh`; it asks you to confirm the active AWS account. For non-interactive use, set `EXPECTED_AWS_ACCOUNT_ID` to the intended 12-digit account ID.
5. **ECR Repository** for Lambda container images:
   ```bash
   aws ecr create-repository --repository-name url-shortener-api --region ap-southeast-1
   ```
6. **ACM Certificate** in `us-east-1` for custom domains (optional but recommended)
7. **Route53 Hosted Zone** for custom domains (optional)

## Directory Structure

```
terraform/
├── providers.tf           # Provider configuration
├── variables.tf           # Root variables
├── main.tf                # Root module composition
├── outputs.tf             # Root outputs
├── modules/
│   ├── iam/               # IAM roles, policies, Secrets Manager
│   ├── dynamodb/          # DynamoDB tables with GSIs
│   ├── lambda/            # Lambda function (container image)
│   ├── api-gateway/       # HTTP API Gateway + custom domain
│   ├── s3-cloudfront/     # S3 + CloudFront for frontend
│   └── monitoring/        # CloudWatch dashboards, alarms, X-Ray
└── environments/
    └── prod/              # The only AWS deployment environment
```

## Quick Start

### Local development

```bash
docker compose up -d
```

Local/dev runs with Docker Compose and LocalStack. It does not create AWS resources.

Run the same validation used by CI from the repository root:

```bash
./scripts/validate.sh all
```

You can run one part only with `backend`, `frontend`, or `terraform`. After deploying, check the endpoints with:

```bash
API_BASE_URL="https://<api-id>.execute-api.ap-southeast-1.amazonaws.com" \
FRONTEND_URL="https://<cloudfront-domain>" \
./scripts/smoke-test.sh
```

To additionally create a short URL and verify its redirect, set `SMOKE_TEST_ORIGINAL_URL`. That optional check creates a database record which is not automatically deleted.

### Deploy to AWS

The CD workflow deploys only production after CI succeeds on `main`. Configure a required reviewer on the GitHub `production` environment if apply must wait for approval; declaring `environment: production` alone does not enforce approval.

To deploy manually:

```bash
cd terraform/environments/prod
terraform init
terraform plan \
  -var="lambda_image_uri=<your-ecr-image-uri>"
terraform apply \
  -var="lambda_image_uri=<your-ecr-image-uri>"
```

When upgrading a previously deployed table with anonymous URLs from the old schema, run the one-time cleanup before `terraform apply`:

```bash
URLS_TABLE=url-shortener-prod-urls \
AWS_REGION=ap-southeast-1 \
bash ../../scripts/migrate-empty-url-user-ids.sh
```

## Environment Configuration

The project has two supported environments:

| Setting | Local/dev | Production |
|---------|-----------|------------|
| Runtime | Docker Compose + LocalStack | AWS Lambda, API Gateway, DynamoDB, S3, CloudFront |
| AWS resources | None | Created by Terraform |
| Approval | Not required | GitHub production environment |
| Cleanup | `docker compose down -v` | `terraform destroy` |

## Required Variables

Set these in each environment's `main.tf` or via `-var` flags:

| Variable | Description | Required |
|----------|-------------|----------|
| `lambda_image_uri` | ECR image URI for Lambda | Yes (CI/CD sets this) |
| `aws_region` | Region for the application resources | No (`ap-southeast-1`) |
| `domain_name` | Custom domain (e.g., `api.example.com`) | No |
| `hosted_zone_id` | Route53 hosted zone ID | If using custom domain |
| `certificate_arn` | ACM certificate ARN (us-east-1) | If using custom domain |
| `alert_email` | Email for CloudWatch alarms | No; set repository Actions variable `ALERT_EMAIL` in CD |

When `alert_email` is set, Terraform creates subscriptions for application alarms in the application region and CloudFront alarms in `us-east-1`. Confirm both SNS subscription emails. Without an address, alarms and dashboards are still created, but they have no email action.

Before the production plan is applied, CD removes legacy empty `UserId` attributes from the URLs table if `UserIdIndex` is not active. Earlier versions stored anonymous URLs with `UserId=""`; DynamoDB index keys cannot be empty, so the deployment job migrates those records to sparse-index entries while preserving their short codes and click data. The GitHub deployment role needs `dynamodb:DescribeTable`, `dynamodb:Scan`, and `dynamodb:UpdateItem` on the production URLs table for this one-time cleanup.

## GitHub Actions CI/CD

The workflows (`.github/workflows/ci.yml` and `.github/workflows/cd.yml`) handle:

1. **Backend**: Test, build, publish
2. **Frontend**: Lint, test, build
3. **Docker**: Build the Lambda image in CI; build and push it to ECR after CI succeeds
4. **Terraform**: Format check and validate on CI; production plan after successful CI
5. **Terraform Apply** (Production approval required)
6. **Frontend**: Build without AWS credentials, deploy to S3, invalidate CloudFront, then smoke-test API and frontend

### Required GitHub Secrets

| Secret | Description |
|--------|-------------|
| `AWS_ACCOUNT_ID` | 12-digit AWS account ID |
No API URL secret is needed; CD reads the API URL from Terraform after deployment and builds the frontend with it.

### GitHub Actions OIDC Role

Create a GitHub Actions OIDC provider and a dedicated deployment role. Restrict its trust policy to this repository's `main` branch for ECR push, plan, and post-approval frontend deployment jobs, and the `production` environment for the apply job:

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Effect": "Allow",
      "Principal": {
        "Federated": "arn:aws:iam::<ACCOUNT_ID>:oidc-provider/token.actions.githubusercontent.com"
      },
      "Action": "sts:AssumeRoleWithWebIdentity",
      "Condition": {
        "StringEquals": {
          "token.actions.githubusercontent.com:aud": "sts.amazonaws.com",
          "token.actions.githubusercontent.com:sub": [
            "repo:hoanganh-p/serverless-url-shortener:ref:refs/heads/main",
            "repo:hoanganh-p/serverless-url-shortener:environment:production"
          ]
        }
      }
    }
  ]
}
```

Do not attach `AdministratorAccess`. The deployment role needs a custom policy for ECR image publishing, Terraform-managed resources, frontend S3 uploads, CloudFront invalidations, and destroy cleanup. If `delete_state_backend` is selected, it also needs permission to list/delete versions in the state bucket, delete that bucket, and delete the DynamoDB lock table. Derive and review the Terraform portion from an actual plan rather than granting broad permissions by guesswork:

```bash
cd terraform/environments/prod
umask 077
terraform plan -var="lambda_image_uri=<your-ecr-image-uri>" -out=/tmp/url-shortener.tfplan
terraform show -json /tmp/url-shortener.tfplan > /tmp/url-shortener-plan.json
chmod 600 /tmp/url-shortener.tfplan /tmp/url-shortener-plan.json
uvx iam-policy-autopilot@latest generate-policies \
  /tmp/url-shortener-plan.json \
  --region ap-southeast-1 \
  --account <AWS_ACCOUNT_ID> \
  --pretty
```

Terraform plan files can contain secret values. Keep them on encrypted storage, do not commit or upload them, review the generated policy, and remove both plan files after use. The generated plan policy does not include the separate ECR, S3, or CloudFront CLI operations in the workflow; scope those permissions to the named repository, bucket, and distribution. Test the custom policy before removing any existing permissions from the role.

For stronger separation of duties, add a second reviewer and enable prevention of self-review in the repository's `production` environment settings.

## Local Development

Use Docker Compose with LocalStack:

```bash
# Start all services
docker-compose up -d

# View logs
docker-compose logs -f api

# Run tests
docker-compose exec api dotnet test

# Stop
docker-compose down -v
```

## Custom Domain Setup

1. Request ACM certificate in `us-east-1`:
   ```bash
   aws acm request-certificate \
     --domain-name "*.yourdomain.com" \
     --validation-method DNS \
     --region us-east-1
   ```

2. Create Route53 hosted zone (or use existing)

3. Update environment config:
   ```hcl
   domain_name     = "api.yourdomain.com"
   hosted_zone_id  = "ZXXXXXXXXXXXXX"
   certificate_arn = "arn:aws:acm:us-east-1:XXXXXXXXXXXX:certificate/..."
   ```

4. Apply Terraform

## Monitoring

After deployment, access CloudWatch Dashboard:
```
https://ap-southeast-1.console.aws.amazon.com/cloudwatch/home?region=ap-southeast-1#dashboards:name=url-shortener-prod-overview
```

Key metrics monitored:
- Lambda: Invocations, Errors, Duration, Throttles, Concurrent Executions
- API Gateway: Requests, 4xx/5xx, Latency, Integration Latency
- DynamoDB: Consumed RCU/WCU, Throttled Requests
- CloudFront: Requests, Error Rates, Data Transfer (CloudFront metrics are queried in `us-east-1`)
- X-Ray: Lambda active tracing is configured; verify sampled traces in AWS before claiming end-to-end tracing. API Gateway request/response data tracing remains disabled.

Alarms configured:
- Lambda errors > 5/5min
- Lambda p99 duration > 10s
- Lambda throttles > 0
- API Gateway 5xx > 10/5min
- API Gateway latency p99 > 5s
- DynamoDB throttles > 0
- CloudFront 4xx rate > 5%, 5xx rate > 1%

## Cost Optimization

- **DynamoDB**: PAY_PER_REQUEST for unpredictable workloads
- **Lambda**: Right-size memory for the workload
- **CloudFront**: Use `PriceClass_100` for the demo deployment
- **Local dev**: Docker Compose + LocalStack avoids AWS dev infrastructure costs
- **Demo environment**: Destroy production after recording; verify that no AWS resources remain

## Security

- **IAM**: Least-privilege roles for Lambda
- **Secrets**: JWT secret in AWS Secrets Manager
- **Encryption**: DynamoDB encryption at rest, TLS in transit
- **WAF**: Not currently deployed; add AWS WAF if the demo needs managed web request filtering.
- **VPC**: Optional - Lambda can run in VPC for private DynamoDB access

## Cleanup

You can run `.github/workflows/destroy.yml` from **Actions → Destroy - URL Shortener → Run workflow** on the `main` branch. Type `DESTROY`, inspect the destroy plan, then approve the `production` environment job. This destroys the Terraform-managed application resources and deletes ECR images while retaining the ECR repository.

The optional `delete_state_backend` input also deletes all versions and delete markers in the dedicated Terraform state bucket, then deletes the DynamoDB lock table. Select it only if you will not deploy again without recreating the backend; once deleted, Terraform can no longer initialize its remote state.

For manual cleanup:

```bash
# Destroy the production demo environment
cd terraform/environments/prod
terraform destroy

# Remove the ECR repository and all images if not using the destroy workflow.
# Recreate it with the ECR setup command before the next deployment.
aws ecr delete-repository \
  --repository-name url-shortener-api \
  --region ap-southeast-1 \
  --force
```

The frontend bucket is disposable and configured for Terraform to empty it during destroy. Deployments retain old content-hashed assets until teardown so users with a cached `index.html` can still load them.
The ECR repository is created separately from Terraform; Terraform manages a lifecycle policy that retains only its five most recently pushed images. The destroy workflow deletes its images but retains the repository so the next CD run can push to it.

## Troubleshooting

### Lambda Timeout
Increase `lambda_timeout` variable (max 900s / 15min)

### DynamoDB Throttling
Switch to PROVISIONED billing mode with autoscaling, or increase RCU/WCU

### CloudFront Cache Issues
```bash
aws cloudfront create-invalidation --distribution-id <DIST_ID> --paths "/*"
```

### Terraform State Lock
```bash
terraform force-unlock <LOCK_ID>
```

## Useful Commands

```bash
# Format code
terraform fmt -recursive

# Validate configuration
terraform validate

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
- [CloudFront Functions](https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/cloudfront-functions.html)
