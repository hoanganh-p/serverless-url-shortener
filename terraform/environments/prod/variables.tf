variable "aws_region" {
  description = "AWS region for the application resources"
  type        = string
  default     = "us-east-1"
}

variable "lambda_image_uri" {
  description = "Published Lambda container image URI"
  type        = string
  default     = ""
}

variable "alert_email" {
  description = "Email address subscribed to CloudWatch alarm notifications"
  type        = string
  default     = ""
}

variable "route53_zone_name" {
  description = "Route 53 hosted zone name"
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

variable "enable_waf" {
  description = "Enable WAF managed rules"
  type        = bool
  default     = true
}

variable "waf_rate_limit" {
  description = "Maximum requests per five-minute period per IP"
  type        = number
  default     = 2000
}
