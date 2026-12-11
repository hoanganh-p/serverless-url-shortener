locals {
  # Full resource name prefix
  name_prefix = "${var.project_name}-${var.environment}"

  # Merge common tags
  tags = merge({
    Name        = local.name_prefix
    Project     = var.project_name
    Environment = var.environment
  }, var.common_tags)
}

resource "aws_route53_zone" "custom" {
  count = var.route53_zone_name != "" ? 1 : 0
  name  = var.route53_zone_name
  tags  = local.tags
}

resource "aws_acm_certificate" "custom" {
  count             = var.route53_zone_name != "" && var.frontend_domain_name != "" && var.api_domain_name != "" ? 1 : 0
  domain_name       = var.frontend_domain_name
  validation_method = "DNS"

  subject_alternative_names = [
    var.api_domain_name
  ]

  lifecycle {
    create_before_destroy = true
  }

  tags = local.tags
}

resource "aws_route53_record" "certificate_validation" {
  for_each = var.route53_zone_name != "" && var.frontend_domain_name != "" && var.api_domain_name != "" ? {
    for dvo in aws_acm_certificate.custom[0].domain_validation_options : dvo.domain_name => {
      name   = dvo.resource_record_name
      record = dvo.resource_record_value
      type   = dvo.resource_record_type
    }
  } : {}

  allow_overwrite = true
  name            = each.value.name
  records         = [each.value.record]
  ttl             = 60
  type            = each.value.type
  zone_id         = aws_route53_zone.custom[0].zone_id
}

resource "aws_acm_certificate_validation" "custom" {
  count                   = var.route53_zone_name != "" && var.frontend_domain_name != "" && var.api_domain_name != "" ? 1 : 0
  certificate_arn         = aws_acm_certificate.custom[0].arn
  validation_record_fqdns = [for record in aws_route53_record.certificate_validation : record.fqdn]
}

# ============================================================
# IAM Module - Roles and Policies
# ============================================================
module "iam" {
  source = "./modules/iam"

  name_prefix          = local.name_prefix
  environment          = var.environment
  project_name         = var.project_name
  tags                 = local.tags
  dynamodb_table_names = [module.dynamodb.users_table_name, module.dynamodb.urls_table_name]
  enable_xray          = var.enable_xray
}

# ============================================================
# DynamoDB Module - Tables
# ============================================================
module "dynamodb" {
  source = "./modules/dynamodb"

  name_prefix            = local.name_prefix
  environment            = var.environment
  project_name           = var.project_name
  tags                   = local.tags
  billing_mode           = var.dynamodb_billing_mode
  ttl_attribute          = var.dynamodb_ttl_attribute
  point_in_time_recovery = var.environment != "dev"
}

# ============================================================
# Lambda Module - Container-based Lambda Functions
# ============================================================
module "lambda" {
  source = "./modules/lambda"

  name_prefix          = local.name_prefix
  environment          = var.environment
  project_name         = var.project_name
  tags                 = local.tags
  image_uri            = var.lambda_image_uri
  memory_size          = var.lambda_memory_size
  timeout              = var.lambda_timeout
  iam_role_arn         = module.iam.lambda_role_arn
  dynamodb_users_table = module.dynamodb.users_table_name
  dynamodb_urls_table  = module.dynamodb.urls_table_name
  enable_xray          = var.enable_xray
  jwt_secret_arn       = module.iam.jwt_secret_arn
  allowed_origins      = var.allowed_origins
}

# ============================================================
# API Gateway Module - HTTP API
# ============================================================
module "api_gateway" {
  source = "./modules/api-gateway"

  name_prefix       = local.name_prefix
  environment       = var.environment
  project_name      = var.project_name
  tags              = local.tags
  lambda_alias_arns = module.lambda.alias_arns
  api_domain_name   = var.api_domain_name
  certificate_arn   = var.route53_zone_name != "" && var.frontend_domain_name != "" && var.api_domain_name != "" ? aws_acm_certificate_validation.custom[0].certificate_arn : ""
  hosted_zone_id    = var.route53_zone_name != "" ? aws_route53_zone.custom[0].zone_id : ""
  allowed_origins   = var.allowed_origins
}

# ============================================================
# WAF Module - CloudFront and API Gateway Protection
# ============================================================
module "waf" {
  source = "./modules/waf"

  name_prefix   = local.name_prefix
  environment   = var.environment
  tags          = local.tags
  api_stage_arn = module.api_gateway.stage_arn
  enable_waf    = var.enable_waf
  rate_limit    = var.waf_rate_limit
}

# ============================================================
# S3 + CloudFront Module - Frontend Hosting
# ============================================================
module "frontend" {
  source = "./modules/s3-cloudfront"

  name_prefix          = local.name_prefix
  environment          = var.environment
  project_name         = var.project_name
  tags                 = local.tags
  build_path           = var.frontend_build_path
  price_class          = var.cloudfront_price_class
  frontend_domain_name = var.frontend_domain_name
  certificate_arn      = var.route53_zone_name != "" && var.frontend_domain_name != "" && var.api_domain_name != "" ? aws_acm_certificate_validation.custom[0].certificate_arn : ""
  hosted_zone_id       = var.route53_zone_name != "" ? aws_route53_zone.custom[0].zone_id : ""
  web_acl_arn          = module.waf.cloudfront_web_acl_arn
  api_base_url         = module.api_gateway.api_base_url
}

# ============================================================
# Monitoring Module - CloudWatch Dashboards, Alarms, Log Groups
# ============================================================
module "monitoring" {
  source = "./modules/monitoring"

  name_prefix                = local.name_prefix
  environment                = var.environment
  project_name               = var.project_name
  tags                       = local.tags
  lambda_function_names      = module.lambda.function_names
  api_gateway_id             = module.api_gateway.api_id
  dynamodb_users_table       = module.dynamodb.users_table_name
  dynamodb_urls_table        = module.dynamodb.urls_table_name
  cloudfront_distribution_id = module.frontend.distribution_id
  alert_email                = var.alert_email
  enable_xray                = var.enable_xray
}
