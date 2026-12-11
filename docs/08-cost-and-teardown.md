# 08 - Cost and teardown

## Cost principles

The project is designed as a disposable AWS demo. Most infrastructure is serverless, but resources with storage or distribution still cost money or consume Free Tier:

- Lambda invocations and duration
- API Gateway HTTP API requests
- DynamoDB storage and read/write usage
- DynamoDB GSI storage and replicated writes
- CloudFront requests and data transfer
- S3 storage and requests
- CloudWatch logs, metrics, alarms, and dashboards
- X-Ray traces
- Secrets Manager secret storage/API calls
- ECR image storage
- Optional custom domain, ACM, Route53 hosted-zone, and WAF request costs
- SNS email delivery/alerts if configured

Free Tier availability and usage vary by account and region. Do not use an estimate as a billing guarantee.

## Before a demo

1. Confirm the AWS account ID and region.
2. Review the Terraform plan.
3. Check existing resources and Cost Explorer.
4. Set a budget or billing alert when appropriate.
5. Record whether the Terraform state backend is new or shared.
6. Prepare the destroy workflow.

## During a demo

- Prefer short-lived AWS deployments.
- Avoid unnecessary X-Ray or additional CloudWatch metrics.
- Keep the frontend cache configuration reasonable.
- Delete or prune test records and image tags.
- Revoke or remove demo credentials when finished.

## Manual destroy

```bash
cd terraform/environments/prod
terraform destroy
```

Terraform can remove the application stack only if it can access the S3 state and DynamoDB lock backend.

The frontend S3 bucket is configured with `force_destroy`, but confirm the plan before applying destruction.

## GitHub destroy workflow

Run **Actions → Destroy - URL Shortener → Run workflow** on `main`, provide:

- Confirmation text `DESTROY`
- Optional `delete_state_backend`

The workflow:

1. Validates branch and confirmation.
2. Creates a Terraform destroy plan.
3. Uploads the plan for short retention.
4. Waits for `production` environment approval.
5. Applies the destroy plan.
6. Deletes ECR images.
7. Optionally deletes state bucket versions/delete markers and the DynamoDB lock table.

It retains the ECR repository by default.

## State backend cleanup

Keep `delete_state_backend=false` when you may redeploy.

Enable `delete_state_backend=true` only for full teardown. After backend deletion:

- Terraform state is gone.
- The DynamoDB lock table is gone.
- The next deployment must recreate both resources and Terraform state.

The workflow needs permissions for S3 version/delete-marker cleanup and the DynamoDB lock table deletion.

## Resources outside Terraform

These normally require separate bootstrap or teardown:

- Terraform state S3 bucket
- Terraform lock DynamoDB table
- GitHub OIDC provider
- GitHub Actions IAM role
- ECR repository

The destroy workflow does not remove the ECR repository.

## Teardown verification

After approval and workflow success:

1. Check CloudFront distributions.
2. Check S3 buckets.
3. Check Lambda functions, API Gateway, DynamoDB tables, and ECR images.
4. Check Secrets Manager, log groups, IAM roles, and SNS topics.
5. Check active billable resources in AWS Cost Explorer.
6. Confirm no unexpected data transfer or log ingestion continues.

If `delete_state_backend=false`, the state bucket and lock table may intentionally remain.
