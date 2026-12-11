variable "name_prefix" {
  type        = string
  description = "Resource name prefix"
}

variable "environment" {
  type        = string
  description = "Environment name"
}

variable "project_name" {
  type        = string
  description = "Project name"
}

variable "tags" {
  type        = map(string)
  description = "Tags for resources"
  default     = {}
}

variable "lambda_alias_arns" {
  type        = map(string)
  description = "Qualified ARNs for the live Lambda aliases by function group"
}

variable "api_domain_name" {
  type        = string
  description = "API custom domain name"
  default     = ""
}

variable "certificate_arn" {
  type        = string
  description = "ACM certificate ARN (us-east-1)"
  default     = ""
}

variable "hosted_zone_id" {
  type        = string
  description = "Route53 hosted zone ID"
  default     = ""
}

variable "allowed_origins" {
  type        = string
  description = "CORS allowed origins"
  default     = "*"
}
