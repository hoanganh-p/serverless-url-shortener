# 03 - Security and secrets

## Authentication

- Passwords are hashed with BCrypt.
- Successful login returns a JWT.
- Protected routes use ASP.NET Core `[Authorize]`.
- JWT issuer, audience, lifetime, signing key, and validation settings are configured by infrastructure.
- The signing key is stored in AWS Secrets Manager, not a source file.

The project also has application route rate limiting and API Gateway route throttling.

## AWS identity

The three Lambda functions currently share one execution role, which is separate from the GitHub Actions deployment role:

- Each Lambda can write logs/X-Ray, access both DynamoDB tables and GSIs, read the JWT secret, and emit namespace-scoped metrics.
- GitHub Actions uses temporary OIDC credentials.
- Static AWS access keys should not be stored in GitHub Actions secrets.

The GitHub OIDC trust policy should be limited to this repository and to `main` plus the `production` environment subject. Review and derive deployment permissions from Terraform plan output rather than attaching broad administrator policies.

## Secrets

- `.env.example` contains placeholders only.
- Never commit `.env`, AWS credentials, JWT secrets, Terraform state, or plan files.
- Terraform state is encrypted in S3 and protected by a DynamoDB lock table.
- Secrets Manager recovery window is configured to zero in the disposable demo environment.

For a persistent production environment, enable Secrets Manager and state recovery controls appropriate to the recovery requirements.

## Network and public access

- The frontend S3 bucket blocks public access.
- CloudFront uses an Origin Access Control policy to read it.
- API Gateway is the public API entry point.
- HTTPS is terminated by AWS endpoints and custom domains use TLS certificates.
- Lambda is not placed in a VPC.
- API Gateway access logging stores request metadata but data tracing is disabled.

## Input and error handling

- ASP.NET Core validates required request fields and URL format.
- Password minimum length is checked during registration.
- Protected actions require the authenticated user to own the URL.
- Unexpected exceptions are handled by the API exception pipeline.
- Avoid including secret values or detailed exception payloads in public responses.

## Data protection

- DynamoDB tables use AWS-owned/server-side encryption.
- Production point-in-time recovery is enabled.
- Production table deletion protection is enabled.
- DynamoDB TTL attribute is configured but application expiration behavior must be reviewed before relying on it.

## CORS

The API accepts configured origins. When custom frontend domain configuration is enabled, the production root module sets CORS to the HTTPS frontend origin. Otherwise it uses the configured or wildcard value.

## WAF

Terraform can deploy two AWS WAF Web ACLs:

- A `CLOUDFRONT` Web ACL associated with the frontend distribution.
- A `REGIONAL` Web ACL associated with the API Gateway `$default` stage.

The baseline enables AWS Managed Rules for common web vulnerabilities, known bad inputs, and IP reputation, plus a per-IP five-minute rate limit. WAF metrics are enabled in CloudWatch. WAF logging and application-specific rules are optional follow-up improvements.

WAF is not conditional on Route 53 or custom domains. It protects both AWS-generated endpoints and custom-domain endpoints.

## Current gaps

The project does not currently deploy:

- A VPC or private database endpoint.
- MFA or Cognito.
- Separate Lambda execution roles with per-function DynamoDB and Secrets Manager access.
- Independent IAM roles for CI plan, apply/deploy, and ECR push.
- Email uniqueness enforcement.
- Bot, DDoS, or fraud controls beyond API throttling.

These gaps should be called out honestly in a portfolio description.
