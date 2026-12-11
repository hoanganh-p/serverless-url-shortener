variable "aws_region" {
  description = "AWS region for resources"
  type        = string
  default     = "us-east-1"
}

variable "environment" {
  description = "AWS deployment environment"
  type        = string
  validation {
    condition     = var.environment == "prod"
    error_message = "The only AWS deployment environment is prod. Use Docker Compose for local development."
  }
}

variable "project_name" {
  description = "Project name prefix for resources"
  type        = string
  default     = "url-shortener"
}

variable "route53_zone_name" {
  description = "Route 53 hosted zone name, for example example.com"
  type        = string
  default     = ""
}

variable "frontend_domain_name" {
  description = "Frontend custom domain name"
  type        = string
  default     = ""
}

variable "api_domain_name" {
  description = "API custom domain name"
  type        = string
  default     = ""
}

# Lambda configuration
variable "lambda_image_uri" {
  description = "ECR image URI for Lambda function"
  type        = string
  default     = ""
}

variable "lambda_memory_size" {
  description = "Lambda memory in MB"
  type        = number
  default     = 512
}

variable "lambda_timeout" {
  description = "Lambda timeout in seconds"
  type        = number
  default     = 30
}

# DynamoDB configuration
variable "dynamodb_billing_mode" {
  description = "DynamoDB billing mode (PAY_PER_REQUEST or PROVISIONED)"
  type        = string
  default     = "PAY_PER_REQUEST"
}

variable "dynamodb_ttl_attribute" {
  description = "TTL attribute name for auto-expiry"
  type        = string
  default     = "ExpiresAt"
}

# Frontend configuration
variable "frontend_build_path" {
  description = "Path to frontend build output"
  type        = string
  default     = "../frontend/build"
}

variable "cloudfront_price_class" {
  description = "CloudFront price class"
  type        = string
  default     = "PriceClass_100"
}

# Monitoring
variable "alert_email" {
  description = "Email for CloudWatch alarms"
  type        = string
  default     = ""
}

variable "enable_xray" {
  description = "Enable X-Ray tracing"
  type        = bool
  default     = true
}

variable "enable_waf" {
  description = "Enable WAF managed rules for CloudFront and API Gateway"
  type        = bool
  default     = true
}

variable "waf_rate_limit" {
  description = "Maximum requests per five-minute period per IP"
  type        = number
  default     = 2000
}

variable "allowed_origins" {
  description = "Allowed CORS origins"
  type        = string
  default     = "*"
}

# Common tags
variable "common_tags" {
  description = "Common tags for all resources"
  type        = map(string)
  default     = {}
}