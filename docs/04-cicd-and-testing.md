# 04 - CI/CD and testing

## CI/CD pipeline

GitHub Actions uses separate workflows:

- `ci.yml` validates pull requests and pushes to `main`.
- `cd.yml` starts after a successful CI run for a push to `main`.
- `destroy.yml` is a manually dispatched teardown workflow.

The deployment flow is:

```text
CI -> build/push Lambda image -> Terraform plan -> production approval
   -> Terraform apply -> frontend build/deploy -> CloudFront invalidation
   -> smoke test
```

The container image and plan are created before approval. The `production` GitHub environment gates the apply job and subsequent frontend deployment. Approval only applies if required reviewers are configured in GitHub settings.

**CI jobs**

CI checks backend unit tests/build, API and DynamoDB integration tests with LocalStack, frontend tests/build, Terraform formatting and validation, and shell syntax. It builds the Lambda container image, scans it with Trivy for HIGH/CRITICAL vulnerabilities, and scans Terraform configuration with Checkov. Shell scripts are checked with Bash syntax validation, ShellCheck, and Shfmt.

**CD jobs**

After CI succeeds on a push to `main`, CD runs an AWS account/region preflight, pushes the image to ECR using a commit SHA tag and immutable digest for Terraform, plans the production changes, then waits for approval. After apply it builds the frontend without AWS credentials, deploys it through `deploy-frontend.sh`, and runs Lambda state and endpoint checks through `post-deploy-check.sh`.

Terraform outputs expose the custom frontend/API domain URLs when Route 53 variables are configured, so CD smoke tests and frontend build API configuration use public custom endpoints instead of AWS-generated URLs.

**AWS identity**

Deployment jobs use GitHub OIDC to obtain temporary credentials for `GitHubActionsRole`. Configure the trust policy for this repository's `main` branch and `production` environment subject. The exact secret and environment setup are described in [Infrastructure and deployment](02-infrastructure-and-deployment.md).

**Teardown workflow**

The destroy workflow requires running from `main` and entering `DESTROY`. It creates a destroy plan before waiting for `production` approval. By default it keeps the Terraform state backend and ECR repository; backend deletion is an explicit input. See [Cost and teardown](08-cost-and-teardown.md).

**Deployment automation scripts**

- `preflight.sh` verifies AWS credentials and account identity before deployment.
- `deploy-frontend.sh` uploads frontend assets and creates a CloudFront invalidation.
- `post-deploy-check.sh` verifies Lambda alias state and runs endpoint smoke tests.
- `rollback.sh <version>` is a confirmed manual operation that restores the `live` Lambda alias to an existing published version.

## Test layers

**Unit tests**

The unit test project covers application services:

- URL validation and short-code generation
- Collision retry behavior
- Existing and missing URLs
- User ownership
- Update/delete/deactivate behavior
- Click increment
- User registration and login credentials

Run:

```bash
dotnet test backend/tests/UrlShortener.UnitTests/UrlShortener.UnitTests.csproj
```

**API integration tests**

The integration test project starts the ASP.NET application using `WebApplicationFactory` and replaces persistence with in-memory repositories.

Coverage includes:

- Health endpoint
- Invalid URL validation
- URL creation and redirect
- Missing short code
- Protected route without bearer token
- Registration and login followed by a protected request
- Auth, URL Management, and Redirect function route isolation

**DynamoDB integration tests**

DynamoDB repository tests run against LocalStack with unique test tables. The tests verify conditional inserts and atomic click increments.

Start LocalStack:

```bash
docker compose up -d localstack
```

Run:

```bash
AWS_ACCESS_KEY_ID=test \
AWS_SECRET_ACCESS_KEY=test \
AWS_DEFAULT_REGION=us-east-1 \
DYNAMODB_ENDPOINT_URL=http://localhost:4566 \
dotnet test backend/tests/UrlShortener.IntegrationTests/UrlShortener.IntegrationTests.csproj \
  --collect "XPlat Code Coverage"
```

## CI test path

GitHub Actions CI runs:

- .NET unit tests (application services, URL validation, auth)
- API and DynamoDB integration tests
- Frontend tests and coverage
- Frontend production build
- .NET build/publish
- Docker Lambda image build
- Terraform format/init/validate
- Bash syntax checks

Test results and coverage are uploaded as workflow artifacts.

## Frontend tests

```bash
cd frontend
npm ci
npm test -- --watchAll=false --coverage
npm run build
```

## Smoke test

After AWS deployment:

```bash
API_BASE_URL="<api-base-url>" \
FRONTEND_URL="<cloudfront-url>" \
./scripts/smoke-test.sh
```

The optional end-to-end creation/redirect check requires:

```bash
SMOKE_TEST_ORIGINAL_URL="https://example.com"
```

That check creates a database record that the script does not delete.

## Future test work

Before describing the project as production-ready, add:

- Browser end-to-end tests
- Password hashing/JWT implementation tests
- DynamoDB user repository tests
- Repository pagination tests
- Email uniqueness tests
- API tests for update/delete/deactivate
- Failure and throttling tests
