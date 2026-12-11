# 01 - Architecture

## System Overview

![Architecture Overview](images/architecture-overview.png)

**Frontend**

The React application is built in CI or locally and deployed to S3. CloudFront provides HTTPS and cache distribution. The S3 bucket is private and CloudFront uses Origin Access Control (OAC). CloudFront serves the SPA and rewrites routes for client-side navigation.

**Backend**

The .NET 10 ASP.NET Core API is packaged once as a Lambda container image and deployed as three Lambda functions. The `FUNCTION_GROUP` setting exposes only the relevant controllers in each function:

- **Auth**: register, login, and current-user endpoints.
- **URL Management**: create, list, view, update, deactivate, and delete URLs.
- **Redirect**: resolve `GET /{code}` and increment click counts.

Each function has its own published version and `live` alias, so API Gateway routes can target them independently. They currently share the same image, release cycle, and IAM execution role.

The source follows API -> application -> domain -> infrastructure layering:

- API controllers validate transport-level requests and authorization.
- Application services implement URL and user business operations.
- Domain entities represent users and short URLs.
- Infrastructure repositories adapt the application to DynamoDB and implement password/JWT services.

**Data**

- The users table uses `UserId` as partition key and `UsernameIndex` as GSI.
- The URLs table uses `ShortCode` as partition key and `UserIdIndex` as GSI.
- Tables use on-demand billing in production.
- Server-side encryption, point-in-time recovery, TTL configuration, and deletion protection are configured in Terraform.
- DynamoDB GSI writes add storage and replicated write usage.

**Authentication**

JWT is generated after successful login and sent as a bearer token. Protected routes use ASP.NET Core `[Authorize]`. The signing secret is stored in AWS Secrets Manager; Lambda reads it during application startup.

**Delivery**

```text
push main -> CI -> CD triggered -> ECR image -> Terraform plan
                                            -> production approval
                                            -> Terraform apply
                                            -> frontend build/upload
                                            -> smoke test
```

CI does not receive AWS credentials for frontend builds. Frontend deploy and smoke-test jobs are separate from build and receive the deployment role.

## Local architecture

Docker Compose runs:

- React/NGINX frontend on port 3000.
- ASP.NET API on port 5000 with all controller groups enabled for local development.
- LocalStack DynamoDB on port 4566.

LocalStack data is disposable. Docker Compose local development does not create AWS account resources.

## Architecture boundaries

The functions are split by business responsibility rather than by individual endpoint. This allows independent scaling, logging, and route integration while avoiding one function per API operation. The shared image and execution role mean code releases and AWS permissions are not yet independently isolated.

No VPC is currently configured. Lambda communicates directly with regional AWS APIs. DynamoDB and Secrets Manager do not require the project to run in a VPC.
