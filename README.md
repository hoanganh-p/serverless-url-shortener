# Serverless URL Shortener

## Project Overview

A full-stack URL shortener built with React and .NET 10, deployed on AWS serverless services and provisioned with Terraform.

The application lets users register and sign in, create short links, track clicks, and manage their URLs. The HTTP API is split into three Lambda functions:

- **Auth** — registration, login, and current-user endpoints.
- **URL Management** — create, list, view, update, deactivate, and delete URLs.
- **Redirect** — resolves `GET /{code}` and redirects visitors to the original URL.

The functions have separate API Gateway integrations and Lambda aliases, but currently share one .NET container image, release cycle, and IAM execution role.

| Area | Technologies |
| --- | --- |
| Frontend | React 18 |
| Backend | .NET 10, ASP.NET Core |
| API and compute | API Gateway HTTP API, AWS Lambda container images |
| Data and secrets | Amazon DynamoDB, AWS Secrets Manager |
| Frontend hosting | Amazon S3, CloudFront |
| Infrastructure and CI/CD | Terraform, GitHub Actions, GitHub OIDC, Amazon ECR |
| Local development | Docker Compose, LocalStack |

## Architecture Diagram

![Architecture Diagram](docs/images/architecture-overview.png)

## Repository Structure

```text
.
├── backend/                    # .NET 10 API (Vertical Slice + Clean Architecture)
│   ├── src/UrlShortener.Api/
│   │   ├── Features/           # Auth │ UrlManagement │ Redirect (vertical slices)
│   │   ├── Extensions/         # Fluent DI registration
│   │   ├── Middleware/         # Global exception handler
│   │   ├── Observability/      # EMF CloudWatch metrics
│   │   ├── Shared/             # Domain + Infrastructure (DI, repos, security)
│   │   ├── Program.cs          # 52-line entry point
│   │   └── LambdaEntryPoint.cs # Container Lambda entry
│   ├── tests/                  # Unit (36) + Integration (API + DynamoDB)
│   └── UrlShortener.sln
├── frontend/                   # React 18 + Vite SPA
│   ├── src/                    # Components, services, styles
│   └── build/                  # Production output → S3
├── terraform/                  # AWS Infrastructure
│   ├── modules/                # iam, dynamodb, lambda, api-gateway, s3-cloudfront, monitoring
│   └── environments/prod/      # Production composition
├── docs/                       # 8 guides + 4 ADRs
├── scripts/
│   ├── aws/                    # Preflight, backend setup, frontend deploy, rollback
│   ├── migration/              # DynamoDB data migration
│   ├── validation/             # Smoke/post-deploy checks and repository validation
│   └── smoke-test.sh
├── localstack-init/            # LocalStack DynamoDB init
├── docker-compose.yml          # Local dev stack
├── .github/workflows/          # ci.yml, cd.yml, destroy.yml
└── .env.example
```

## Prerequisites

**Local development**

- Git
- Docker with Docker Compose

Optional for running components outside Docker:

- .NET 10 SDK
- Node.js and npm

**AWS deployment**

AWS deployment additionally requires an AWS account, AWS CLI, Terraform, a Terraform state S3 bucket and lock table, an ECR repository, and GitHub OIDC/IAM configuration. See [Infrastructure and deployment](docs/02-infrastructure-and-deployment.md) for the setup steps and required permissions.

## Setup & Deployment

**Run locally**

From the repository root:

```bash
cp .env.example .env
docker compose up --build -d
```

- Frontend: [http://localhost:3000](http://localhost:3000)
- API: [http://localhost:5000](http://localhost:5000)
- Health check: [http://localhost:5000/health](http://localhost:5000/health)

Stop the containers with `docker compose down`. To also remove LocalStack's local DynamoDB data, run `docker compose down -v`.

**Validate and test**

Run the repository checks:

```bash
./scripts/validation/validate.sh all
```

To run one group, pass `backend`, `frontend`, `terraform`, or `scripts`, for example `./scripts/validation/validate.sh backend`. API and DynamoDB integration-test instructions are in [Backend test documentation](backend/tests/README.md).

**CI/CD**

Pull requests run the CI checks. A successful CI run for a push to `main` triggers CD: it builds and pushes the Lambda image to ECR, plans and applies Terraform, deploys the frontend to S3/CloudFront, and runs smoke tests. Configure required reviewers on the GitHub `production` environment if deployment approval is required.

## Deploy to AWS

Before deploying, complete the AWS and GitHub setup described in [Infrastructure and deployment](docs/02-infrastructure-and-deployment.md). In particular, configure the state backend, ECR repository, GitHub OIDC trust and deployment role, and the `AWS_ACCOUNT_ID` repository secret.

Custom domains are optional. Set `route53_zone_name`, `frontend_domain_name`, and `api_domain_name` in the production Terraform variables to create Route 53 aliases and an ACM certificate. WAF managed rules are enabled independently and protect CloudFront and API Gateway even before custom domains are configured.

**Deploy through GitHub Actions**

Push or merge a change to `main` that runs CI. After CI succeeds, the CD workflow creates an image and Terraform plan, then applies infrastructure and deploys the frontend. A configured `production` environment reviewer can gate the apply.

**Deploy manually**

Build and push the Lambda image to ECR, then run Terraform from the production environment:

```bash
cd terraform/environments/prod
terraform init
terraform plan -var="lambda_image_uri=<ecr-image-uri>" -out=tfplan
terraform apply tfplan
```

Deploy the frontend build to the S3 bucket and invalidate CloudFront as described in the deployment guide. Do not run these commands against an AWS account until you have reviewed the Terraform plan and confirmed the account and region.

**Remove AWS resources**

Use the manually triggered **Destroy - URL Shortener** workflow in GitHub Actions, or follow [Cost and teardown](docs/08-cost-and-teardown.md). Review the destroy plan before approval. The state backend and ECR repository are retained by default.

## Documentation

- [Architecture](docs/01-architecture.md)
- [Infrastructure and deployment](docs/02-infrastructure-and-deployment.md)
- [Security and secrets](docs/03-security-and-secrets.md)
- [CI/CD and testing](docs/04-cicd-and-testing.md)
- [Operations and monitoring](docs/05-operations-and-monitoring.md)
- [API reference](docs/06-api.md)
- [Local development](docs/07-local-development.md)
- [Cost and teardown](docs/08-cost-and-teardown.md)
- [Architecture Decision Records](docs/adr/README.md)
