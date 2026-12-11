# CloudWatch Log Groups for Lambda functions
resource "aws_cloudwatch_log_group" "lambda" {
  for_each          = toset(["auth", "url-management", "redirect"])
  name              = "/aws/lambda/${var.name_prefix}-${each.key}"
  retention_in_days = var.environment == "prod" ? 30 : 7
  tags              = var.tags
}

# All functions use one image, while FUNCTION_GROUP limits the controllers each
# function exposes. Separate aliases let API Gateway target each independently.
resource "aws_lambda_function" "api" {
  for_each      = toset(["auth", "url-management", "redirect"])
  function_name = "${var.name_prefix}-${each.key}"
  package_type  = "Image"
  role          = var.iam_role_arn
  publish       = true

  image_uri = var.image_uri != "" ? var.image_uri : "public.ecr.aws/lambda/dotnet:10-latest"

  memory_size = var.memory_size
  timeout     = var.timeout

  environment {
    variables = {
      ASPNETCORE_ENVIRONMENT           = var.environment == "prod" ? "Production" : "Development"
      FUNCTION_GROUP                   = each.key
      AWS_REGION                       = data.aws_region.current.name
      DYNAMODB_USERS_TABLE             = var.dynamodb_users_table
      DYNAMODB_URLS_TABLE              = var.dynamodb_urls_table
      JWT_SECRET_ARN                   = var.jwt_secret_arn
      JwtSettings__Issuer              = "url-shortener-api"
      JwtSettings__Audience            = "url-shortener-client"
      JwtSettings__ExpirationInMinutes = "60"
      AllowedOrigins                   = var.allowed_origins
      BaseUrl                          = var.base_url
      AWS_XRAY_DAEMON_ADDRESS          = var.enable_xray ? "127.0.0.1:2000" : ""
      AWS_XRAY_CONTEXT_MISSING         = "LOG_ERROR"
    }
  }

  tracing_config {
    mode = var.enable_xray ? "Active" : "PassThrough"
  }

  logging_config {
    log_format            = "JSON"
    log_group             = aws_cloudwatch_log_group.lambda[each.key].name
    system_log_level      = var.environment == "prod" ? "WARN" : "INFO"
    application_log_level = "DEBUG"
  }

  ephemeral_storage {
    size = 512
  }

  depends_on = [
    aws_cloudwatch_log_group.lambda
  ]
}

resource "aws_lambda_alias" "live" {
  for_each         = aws_lambda_function.api
  name             = "live"
  function_name    = each.value.function_name
  function_version = each.value.version
  description      = "Live traffic alias"
}

# Outputs
output "function_arns" {
  value       = { for key, function in aws_lambda_function.api : key => function.arn }
  description = "Lambda function ARNs by function group"
}

output "function_names" {
  value       = { for key, function in aws_lambda_function.api : key => function.function_name }
  description = "Lambda function names by function group"
}

output "function_versions" {
  value       = { for key, function in aws_lambda_function.api : key => function.version }
  description = "Lambda function versions by function group"
}

output "alias_arns" {
  value       = { for key, alias in aws_lambda_alias.live : key => alias.arn }
  description = "Lambda live alias ARNs by function group"
}

data "aws_region" "current" {}
