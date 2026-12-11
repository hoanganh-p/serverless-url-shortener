# 02 - Infrastructure and deployment

## Infrastructure layout

Terraform is composed of reusable modules under `terraform/modules/` and one AWS environment under `terraform/environments/prod/`.

| Module | Responsibility |
| --- | --- |
| `api-gateway` | HTTP API routes, throttling, access logs, optional custom domain |
| `waf` | CloudFront and regional API Gateway managed-rule Web ACLs |
| `lambda` | Three .NET container functions (Auth, URL Management, Redirect), published versions, `live` aliases, logs, tracing |
| `dynamodb` | Separate users and URLs tables, GSIs, PITR, TTL, encryption |
| `iam` | Shared Lambda execution role and service permissions |
| `s3-cloudfront` | Private frontend bucket, OAC, CDN, SPA route rewrite |
| `monitoring` | CloudWatch dashboard, alarms, optional SNS notifications |

Terraform state is stored in the dedicated S3 backend with a DynamoDB lock table. The backend and ECR repository are bootstrapped outside the application stack.

The application, state bucket, and lock table are configured for `us-east-1`. If an existing state backend or deployed stack is in another region, migrate or review it deliberately before applying: changing a Terraform provider region does not move existing resources or state automatically.

## Deployment model

The production environment is AWS `us-east-1`. GitHub Actions uses OIDC to assume `GitHubActionsRole`; static AWS credentials are not stored in repository secrets.

Deployment starts only after CI succeeds for a push to `main`.

```text
CI success
  -> push shared Lambda image digest to ECR
  -> Terraform init/validate/plan
  -> optional production approval
  -> Terraform apply
  -> build frontend with API URL
  -> upload frontend to S3
  -> invalidate CloudFront
  -> smoke test
```

CD builds one image and deploys it to all three functions. API Gateway routes each endpoint group to its corresponding Lambda alias. The functions share a release cycle and execution role.

Terraform replaces the former single `url-shortener-prod-api` Lambda with three functions named `url-shortener-prod-auth`, `url-shortener-prod-url-management`, and `url-shortener-prod-redirect`. Review the plan before applying this migration; no AWS resources are changed until the workflow is approved and applies the plan.

## Prerequisites

1. AWS account.
2. AWS CLI and Terraform installed.
3. Terraform state S3 bucket and DynamoDB lock table.
4. ECR repository `url-shortener-api`.
5. GitHub OIDC provider and IAM deployment role.
6. `AWS_ACCOUNT_ID` repository secret.
7. Optional `ALERT_EMAIL` repository variable.
8. Required reviewer on the `production` GitHub environment.

## Bootstrap Terraform state

```bash
./scripts/aws/setup-terraform-backend.sh
```

The script confirms the active AWS account by 12-digit account ID and can be run non-interactively with:

```bash
EXPECTED_AWS_ACCOUNT_ID="<account-id>" \
./scripts/aws/setup-terraform-backend.sh
```

## Create ECR

```bash
aws ecr create-repository \
  --repository-name url-shortener-api \
  --region us-east-1
```

CD lifecycle policy retains the five most-recent shared images after apply. The destroy workflow deletes images but retains the repository.

## Configure GitHub

Add the repository secret:

```text
AWS_ACCOUNT_ID=<12-digit-account-id>
```

Configure an environment named `production` and add at least one required reviewer for approval gating.

The OIDC trust policy should accept only the repository's `main` branch and `production` environment subjects. Do not use a broad repository or organization wildcard without a reviewed security requirement.

## Deploy from GitHub

Push or merge a change matching CI paths to `main`.

- CI runs first.
- CD runs after CI success.
- ECR image and Terraform plan are created before approval.
- Terraform apply, frontend deployment, and smoke test wait for environment approval.

## Manual deployment

```bash
cd terraform/environments/prod
terraform init
terraform plan -var="lambda_image_uri=<ecr-image-uri>" -out=tfplan
terraform apply tfplan
```

After apply, use Terraform outputs to retrieve the API URL, frontend URL, S3 bucket, CloudFront distribution, dashboard name, and names/ARNs for the three Lambda functions.

## Migration for legacy URLs

Deployments from the old schema may contain anonymous URLs with an empty `UserId` attribute. The CD workflow runs a migration when `UserIdIndex` is not active:

```bash
URLS_TABLE=url-shortener-prod-urls \
AWS_REGION=us-east-1 \
./scripts/migration/migrate-empty-url-user-ids.sh
```

The migration removes empty attributes; it does not delete URL records.

## Custom domain

Custom domains are optional. Route 53, ACM and WAF are enabled only after the required domain values are provided.

1. Register or acquire the base domain at a registrar or AWS Route 53.
2. Set `route53_zone_name`, `frontend_domain_name`, and `api_domain_name` for the production environment.
3. Terraform creates or manages the hosted zone, ACM certificate, DNS validation records, and frontend/API aliases.
4. The ACM certificate is created in `us-east-1` and covers both custom domains.
5. DNS validation must complete before CloudFront and API Gateway custom domain resources are usable.
6. If the domain was registered outside the Route 53 hosted zone, update the registrar's nameservers to the four names shown on the Terraform-created hosted zone.

Example:

```hcl
route53_zone_name     = "example.com"
frontend_domain_name = "app.example.com"
api_domain_name      = "api.example.com"
enable_waf           = true
waf_rate_limit       = 2000
```

Configure the matching GitHub Actions repository variables `ROUTE53_ZONE_NAME`, `FRONTEND_DOMAIN_NAME`, and `API_DOMAIN_NAME` when custom domains are ready. WAF is independent of Route 53 and is enabled by default in CD with a 2,000-request-per-IP limit.

When `frontend_domain_name` is set, CORS is automatically restricted to the HTTPS frontend domain. When custom domains are not set, deployment continues to use the AWS-provided CloudFront and API Gateway endpoints.

## Rollback

Each Lambda alias `live` points to a published version. Terraform/CI updates all three aliases to the same image digest. The fastest rollback is to redeploy a tested prior commit whose Lambda image tag/digest is still present in ECR.

Frontend rollback requires restoring a known frontend build or rerunning the deployment for the prior commit.
