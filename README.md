# Serverless URL Shortener


## Architecture

```

### What it demonstrates

- HTTP API routing to a versioned Lambda function through a stable `live` alias.
- DynamoDB access patterns backed by GSIs: username lookup and listing a user's URLs use `Query` instead of table scans.
- JWT authentication, AWS Secrets Manager for the signing secret, IAM-scoped access, and request throttling for login, registration, and URL creation.
- Static frontend hosting with private S3 access through CloudFront OAC.
- Terraform-managed CloudWatch dashboards and alarms. CloudFront alarms use the `us-east-1` metrics region.
- GitHub Actions CI/CD using AWS OIDC credentials, with a production plan/apply workflow and a post-deploy smoke check.
- A one-time CD migration removes invalid empty owner-key attributes from pre-GSI anonymous URLs before Terraform creates the user-URL index.

## Repository layout

| Path | Purpose |
| --- | --- |
| `backend/` | .NET API, application/domain layers, persistence, and tests |
| `frontend/` | React single-page application |
| `terraform/` | AWS infrastructure modules and production configuration |
| `localstack-init/` | Local DynamoDB tables and GSIs for Docker Compose |
| `scripts/` | CI validation, smoke checks, and the legacy DynamoDB GSI migration |
| `.github/workflows/` | CI, production CD, and cleanup workflows |

## Run locally

Requirements: Docker Compose, .NET 10 SDK for local .NET commands, Node.js 20+ for frontend commands, and Bash.

```bash
cp .env.example .env
docker compose up --build -d
```

Open the frontend at `http://localhost:3000`; the API health endpoint is `http://localhost:5000/health`. Local development uses LocalStack DynamoDB and does not create AWS resources. After changing the LocalStack table/index schema, recreate its local data volume with `docker compose down -v` before starting it again.

Run the repository validation script:

```bash
./scripts/validate.sh all
```

The script restores/builds/tests/publishes the backend, installs and builds the frontend, validates Terraform, and checks shell syntax. Select `backend`, `frontend`, `terraform`, or `scripts` to run one group.

## CI/CD and AWS deployment

The CI workflow validates pull requests and pushes. After a successful push to `main`, the CD workflow builds and pushes the Lambda image to ECR, creates a Terraform plan, applies it through the `production` environment, builds and uploads the frontend, invalidates CloudFront, then runs endpoint smoke checks.

Before using CD, configure:

1. The GitHub Actions OIDC provider and the `GitHubActionsRole` trust/policy for this repository.
2. The `AWS_ACCOUNT_ID` GitHub Actions secret.
3. The Terraform state backend and ECR repository. See [Terraform deployment details](terraform/README.md).
4. Optionally, the repository Actions variable `ALERT_EMAIL`. When set, Terraform creates email subscriptions for application alarms in `ap-southeast-1` and CloudFront alarms in `us-east-1`. Confirm both subscription emails before expecting notifications.
5. A required reviewer for the GitHub `production` environment if production apply should be gated by approval.

For manual Terraform operations, start in `terraform/environments/prod` and provide a published container image:

```bash
terraform init
terraform plan -var="lambda_image_uri=<account>.dkr.ecr.ap-southeast-1.amazonaws.com/url-shortener-api:<tag>"
terraform apply -var="lambda_image_uri=<account>.dkr.ecr.ap-southeast-1.amazonaws.com/url-shortener-api:<tag>"
```

## Monitoring and cost notes

- DynamoDB uses on-demand billing in production; each GSI adds storage and write cost.
- CloudFront dashboards and alarms use the built-in request, error-rate, and transfer metrics. Cache-hit rate and origin-latency metrics are omitted because AWS requires a separate, billable additional-metrics subscription to publish them.
- SNS email alerts are disabled when `ALERT_EMAIL` is empty. CloudWatch dashboards and alarms still deploy.
- The production configuration uses CloudFront `PriceClass_100` and currently deploys without a custom domain.

## Cost Estimation (ap-southeast-1, monthly)

Assumptions: 1M requests/month, 10GB CloudFront transfer, 512MB Lambda, 30s timeout, on-demand DynamoDB.

| Service | Usage | Est. Monthly Cost |
|---------|-------|-------------------|
| **Lambda** | 1M requests × 300ms avg × 512MB | ~$0.45 |
| **API Gateway HTTP API** | 1M requests | ~$1.00 |
| **DynamoDB (Users + URLs)** | On-demand: 1M reads + 200K writes + 2 GSIs | ~$2.50 |
| **CloudFront** | 10GB data out + 1M requests (PriceClass_100) | ~$1.15 |
| **S3** | 100MB static assets + 1M GET requests | ~$0.03 |
| **CloudWatch** | Logs (1GB ingest + 10GB storage) + 20 alarms + 1 dashboard | ~$2.50 |
| **ECR** | 1 image (500MB) + 1GB transfer | ~$0.10 |
| **Secrets Manager** | 1 secret | ~$0.40 |
| **Route 53** | 1 hosted zone (if custom domain) | ~$0.50 |
| **Total (no custom domain)** | | **~$8.13/month** |
| **Total (with custom domain)** | | **~$8.63/month** |

> **Notes:**
> - Free Tier covers: 1M Lambda requests, 1M API Gateway requests, 25GB DynamoDB reads, 1TB CloudFront transfer (first 12 months)
> - Actual cost at low traffic: **<$1/month** within Free Tier
> - Cost scales linearly with traffic; on-demand DynamoDB avoids capacity planning
> - X-Ray tracing adds ~$0.50/million traces (optional, enabled by default)

## Architecture Decisions (ADR)

See [docs/adr/](docs/adr/) for Architecture Decision Records documenting key choices.
