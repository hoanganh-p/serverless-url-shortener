# 05 - Operations and monitoring

## Standard health checks

**API**

```bash
curl --fail --silent --show-error "$API_BASE_URL/health"
```

**Frontend**

```bash
curl --fail --silent --show-error "$FRONTEND_URL"
```

## Where to observe

- Lambda logs:
  - `/aws/lambda/url-shortener-prod-auth`
  - `/aws/lambda/url-shortener-prod-url-management`
  - `/aws/lambda/url-shortener-prod-redirect`
- API Gateway logs: `/aws/apigateway/url-shortener-prod-api`
- CloudWatch dashboard: `url-shortener-prod-overview`
- DynamoDB metrics: AWS/DynamoDB
- Lambda metrics: AWS/Lambda
- API Gateway metrics: AWS/ApiGateway
- CloudFront metrics: AWS/CloudFront in `us-east-1`
- X-Ray: traces for all three Lambda functions

## Useful metrics

Monitor:

- Lambda errors, duration p99, throttles, concurrent execution, and invocation count.
- API Gateway 4xx/5xx, latency, request count, and throttling.
- DynamoDB throttled requests and consumed capacity.
- CloudFront 4xx/5xx and data transfer.
- Custom EMF metrics: `UrlsCreated`, `Redirects`, and `UrlCreationErrors`.

## Configured alarms

Production alarms include:

- More than 5 errors in five minutes for any Lambda function.
- Lambda p99 duration over 10 seconds for two periods for any function.
- Throttles above zero for any function.
- No invocations across all three functions for 15 minutes.
- More than 10 API Gateway 5xx responses in five minutes.
- More than 100 API Gateway 4xx responses in five minutes.
- API Gateway p99 latency over five seconds.
- DynamoDB throttles for users or URLs.
- CloudFront 4xx above 5% or 5xx above 1%.

When `ALERT_EMAIL` is empty, alarm resources exist but SNS email actions are not created. Confirm SNS subscription emails before relying on notifications.

## Troubleshooting

**Lambda timeout**

Check:

1. Lambda duration and p99 alarm.
2. CloudWatch logs for downstream calls.
3. DynamoDB latency and retries.
4. Secrets Manager startup reads.
5. Lambda timeout vs API Gateway 30-second integration timeout.

The production Lambda timeout is 30 seconds.

**DynamoDB throttling**

Check consumed/read/write capacity and throttled requests by table. The production billing mode is `PAY_PER_REQUEST`, but hot partitions or GSI write pressure can still require key-model or traffic changes.

Avoid ad-hoc table scans for application reads.

**Terraform state lock**

Terraform state uses an S3 backend and DynamoDB lock table.

```bash
terraform force-unlock "<lock-id>"
```

Only unlock after confirming no Terraform process is still running. A lock is a safety mechanism, not a failed deployment to retry casually.

**CloudFront cache issue**

Invalidate:

```bash
aws cloudfront create-invalidation \
  --distribution-id "<distribution-id>" \
  --paths "/*"
```

Do not use invalidation for normal content-hash asset deployment when cache configuration is sufficient.

**No X-Ray data**

Confirm:

- Lambda active tracing is enabled.
- The Lambda execution role permits X-Ray segment and telemetry writes.
- X-Ray context and sampled requests exist.
- The application/SDK emits trace context where supported.

API Gateway request/response data tracing is intentionally disabled.

## Release verification

After deployment:

1. Run the smoke test.
2. Open the CloudWatch dashboard.
3. Test login/registration and URL creation.
4. Verify one redirect and click increment.
5. Check Lambda, API Gateway, and DynamoDB metrics.
6. Keep the Terraform plan and deployment logs for the session.
7. Destroy or retain resources based on the demo schedule.
