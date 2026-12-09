variable "aws_region" {
  description = "AWS region for the application resources"
  type        = string
  default     = "ap-southeast-1"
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

variable "domain_name" {
  description = "Optional custom domain name"
  type        = string
  default     = ""
}

variable "hosted_zone_id" {
  description = "Route 53 hosted zone ID for the custom domain"
  type        = string
  default     = ""
}

variable "certificate_arn" {
  description = "ACM certificate ARN in us-east-1 for the custom domain"
  type        = string
  default     = ""
}
