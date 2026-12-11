# ADR 001: Use Lambda Container Images over Zip Deployments

## Status
Accepted

## Context
We need to deploy a .NET 10 ASP.NET Core API to AWS Lambda. Options:
1. **Zip deployment** (traditional): Package compiled DLLs + dependencies into a .zip
2. **Container image**: Package as Docker image, push to ECR, deploy to Lambda

## Decision
Use **Lambda Container Images** (10 GB max, ARM64/x86_64 support).

## Consequences

**Positive**
- **Local parity**: Exact same image runs locally (`docker run`) and in Lambda — eliminates "works on my machine"
- **Layer caching**: Docker layer caching speeds up CI builds significantly
- **Large dependencies**: 10 GB limit vs 250 MB (zipped) / 50 MB (direct) — no dependency trimming needed
- **Custom runtime**: Full control over base image (security patches, native deps)
- **ECR integration**: Image scanning, lifecycle policies, cross-account sharing
- **ARM64 ready**: Graviton2 support via `public.ecr.aws/lambda/dotnet:10-arm64`

**Negative**
- **Cold start**: Slightly larger image → marginally longer cold start (~100-200ms)
- **ECR dependency**: Requires ECR repo, IAM permissions for `ecr:GetDownloadUrlForLayer`
- **Build complexity**: Multi-stage Dockerfile needed for optimal size

## Alternatives Considered
| Option | Rejected Because |
|--------|------------------|
| Zip + Lambda Layers | Layer versioning complexity, 250 MB limit, no local parity |
| Lambda Extensions | Adds complexity, not needed for this use case |
| Fargate | Overkill for request/response API, higher baseline cost |

## References
- [AWS Lambda Container Image docs](https://docs.aws.amazon.com/lambda/latest/dg/images-create.html)
- [.NET on Lambda Container Images](https://github.com/aws/aws-lambda-dotnet/tree/master/Images)