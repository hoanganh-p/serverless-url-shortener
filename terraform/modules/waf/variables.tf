variable "name_prefix" {
  type        = string
  description = "Resource name prefix"
}

variable "environment" {
  type        = string
  description = "Deployment environment"
}

variable "tags" {
  type        = map(string)
  description = "Common resource tags"
  default     = {}
}

variable "api_stage_arn" {
  type        = string
  description = "API Gateway default stage ARN"
  default     = ""
}

variable "enable_waf" {
  type        = bool
  description = "Create WAF Web ACLs"
  default     = false
}

variable "rate_limit" {
  type        = number
  description = "Five-minute request limit per IP"
  default     = 2000
}
