# ADR 004: GitHub Actions OIDC + EMF for CloudWatch Metrics

## Status
Accepted

## Context
Two infrastructure decisions:
1. **CI/CD Authentication**: How to authenticate GitHub Actions to AWS
2. **Custom Metrics**: How to emit application-level metrics (URLs created, redirects, errors)

## Decision 1: GitHub Actions → AWS via OIDC (No Static Credentials)

**Approach**
- GitHub Actions requests OIDC token from GitHub's IdP
- AWS STS `AssumeRoleWithWebIdentity` exchanges token for temporary credentials
- Role `GitHubActionsRole` in target AWS account trusts GitHub's OIDC provider

**Consequences**
| Positive | Negative |
|----------|----------|
| No long-lived AWS keys in GitHub Secrets | Requires initial setup (OIDC provider + IAM role) |
| Short-lived tokens (15-60 min) | Slightly more complex than `aws-actions/configure-aws-credentials` with keys |
| Automatic rotation | Must configure `sub` claim for repo/branch scoping |
| Audit trail via CloudTrail | |

**Implementation**
```yaml
# .github/workflows/cd.yml
permissions:
  id-token: write
  contents: read

steps:
  - uses: aws-actions/configure-aws-credentials@v4
    with:
      role-to-assume: arn:aws:iam::${{ secrets.AWS_ACCOUNT_ID }}:role/GitHubActionsRole
      aws-region: us-east-1
```

**IAM Trust Policy (GitHubActionsRole)**
```json
{
  "Version": "2012-10-17",
  "Statement": [{
    "Effect": "Allow",
    "Principal": {"Federated": "arn:aws:iam::${ACCOUNT_ID}:oidc-provider/token.actions.githubusercontent.com"},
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
  }]
}
```

---

## Decision 2: Embedded Metric Format (EMF) for Custom Metrics

**Approach**
Emit structured JSON logs from Lambda; CloudWatch automatically extracts metrics.

**Consequences**
| Positive | Negative |
|----------|----------|
| **Zero API calls** — no `PutMetricData` latency/cost | Requires CloudWatch Logs ingestion (already enabled) |
| **No extra IAM permissions** — uses existing `logs:PutLogEvents` | Logs must be JSON with specific `_aws` structure |
| **Auto-dimension extraction** — filters by Environment, etc. | Learning curve for EMF schema |
| **High cardinality safe** — dimensions from log fields | Not queryable via PromQL (use CloudWatch Insights) |
| **Works with X-Ray** — correlates traces + metrics | |

**EMF Structure (from `UrlShortenerMetrics.cs`)**
```json
{
  "_aws": {
    "Timestamp": 1733760000000,
    "CloudWatchMetrics": [{
      "Namespace": "UrlShortener",
      "Dimensions": [["Environment"]],
      "Metrics": [{"Name": "Redirects", "Unit": "Count"}]
    }]
  },
  "Environment": "prod",
  "Redirects": 1
}
```

**Dashboard Query**
```json
["UrlShortener", "Redirects", "Environment", "prod", {"stat": "Sum"}]
```

**Alternatives Considered**
| Option | Rejected Because |
|--------|------------------|
| `PutMetricData` SDK calls | Adds latency, needs `cloudwatch:PutMetricData` permission, costs $0.30/million metrics |
| CloudWatch Metric Filters (from plain logs) | Regex-based, brittle, no dimension support |
| Prometheus + Grafana | Extra infrastructure, not serverless-native |
| OpenTelemetry Collector | Sidecar adds complexity/cost for simple use case |

**References**
- [EMF Documentation](https://docs.aws.amazon.com/AmazonCloudWatch/latest/monitoring/CloudWatch_Embedded_Metric_Format.html)
- [EMF for .NET](https://github.com/aws/aws-embedded-metrics-dotnet)
- [GitHub Actions OIDC](https://docs.github.com/en/actions/deployment/security-hardening-your-deployments/about-security-hardening-with-openid-connect)