# ============================================================
# Production Environment Configuration
# ============================================================

terraform {
  backend "s3" {
    bucket         = "url-shortener-terraform-state"
    key            = "prod/terraform.tfstate"
    region         = "ap-southeast-1"
    dynamodb_table = "terraform-locks"
    encrypt        = true
  }
}

resource "aws_ecr_lifecycle_policy" "lambda" {
  repository = "url-shortener-api"

  policy = jsonencode({
    rules = [{
      rulePriority = 1
      description  = "Keep the five most recently pushed Lambda images"
      selection = {
        tagStatus   = "any"
        countType   = "imageCountMoreThan"
        countNumber = 5
      }
      action = {
        type = "expire"
      }
    }]
  })
}

module "url_shortener" {
  source = "../../"

  aws_region             = var.aws_region
  environment            = "prod"
  project_name           = "url-shortener"
  lambda_memory_size     = 1024
  lambda_timeout         = 30
  dynamodb_billing_mode  = "PAY_PER_REQUEST"
  cloudfront_price_class = "PriceClass_100"
  enable_xray            = true
  alert_email            = var.alert_email

  # Frontend
  frontend_build_path = "../frontend/build"

  # Use AWS-provided endpoints for a disposable demo deployment.
  domain_name     = var.domain_name
  hosted_zone_id  = var.hosted_zone_id
  certificate_arn = var.certificate_arn

  # Lambda image (will be set by CI/CD)
  lambda_image_uri = var.lambda_image_uri

  common_tags = {
    CostCenter  = "engineering"
    Team        = "platform"
    Tier        = "production"
    Criticality = "high"
  }
}
