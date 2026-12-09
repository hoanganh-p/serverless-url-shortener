# ADR 002: Use API Gateway HTTP API over REST API

## Status
Accepted

## Context
Need a managed API gateway for the URL Shortener Lambda function. Options:
1. **API Gateway REST API** (v1): Full-featured, WebSocket, API keys, usage plans, request/response transformation
2. **API Gateway HTTP API** (v2): Lightweight, lower latency, lower cost, native JWT authorizer, CORS, automatic deployments

## Decision
Use **API Gateway HTTP API**.

## Consequences

### Positive
- **Cost**: ~$1.00/million requests vs $3.50/million (REST API) — **71% cheaper**
- **Latency**: ~10ms lower average latency (no XML transformation layer)
- **Native JWT Authorizer**: Built-in `AWS::ApiGateway::Authorizer` with `IdentitySource: $request.header.Authorization` — no Lambda authorizer needed
- **Automatic Deployments**: `$default` stage auto-deploys on integration change
- **CORS**: Native `CorsConfiguration` — no Lambda proxy integration workaround
- **Payload Format v2.0**: Simpler event structure, direct Lambda integration

### Negative
- **No API Keys / Usage Plans**: Not needed for this public URL shortener
- **No Request/Response Transformation**: Not needed (Lambda handles validation)
- **No Private Integrations**: Not needed (public API)
- **No WebSocket**: Not needed (REST API)

## Alternatives Considered
| Option | Rejected Because |
|--------|------------------|
| REST API | 3.5x cost, higher latency, Lambda authorizer adds complexity/cost |
| ALB + Lambda | Higher baseline cost ($22.50/month), less API-specific features |
| CloudFront Functions + Lambda@Edge | Overengineering for this use case |

## Implementation Notes
- `AWS::ApiGatewayV2::Api` with `ProtocolType: HTTP`
- `AWS::ApiGatewayV2::Authorizer` with `AuthorizerType: JWT`, `IdentitySource: ["$request.header.Authorization"]`
- `AWS::ApiGatewayV2::Route` with `AuthorizationType: JWT`
- `AWS::ApiGatewayV2::Stage` with `AutoDeploy: true`

## References
- [HTTP API vs REST API](https://docs.aws.amazon.com/apigateway/latest/developerguide/http-api-vs-rest.html)
- [HTTP API JWT Authorizer](https://docs.aws.amazon.com/apigateway/latest/developerguide/http-api-jwt-authorizer.html)