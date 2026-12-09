# ============================================================
# DynamoDB Module - Separate tables with access-pattern GSIs
# ============================================================

# Users Table
resource "aws_dynamodb_table" "users" {
  name                        = "${var.name_prefix}-users"
  billing_mode                = var.billing_mode
  hash_key                    = "UserId"
  deletion_protection_enabled = var.environment == "prod"

  attribute {
    name = "UserId"
    type = "S"
  }

  attribute {
    name = "Username"
    type = "S"
  }

  global_secondary_index {
    name            = "UsernameIndex"
    hash_key        = "Username"
    projection_type = "ALL"
  }

  ttl {
    attribute_name = var.ttl_attribute
    enabled        = true
  }

  point_in_time_recovery {
    enabled = var.point_in_time_recovery
  }

  server_side_encryption {
    enabled = true
  }

  tags = var.tags
}

# ShortUrls Table
resource "aws_dynamodb_table" "urls" {
  name                        = "${var.name_prefix}-urls"
  billing_mode                = var.billing_mode
  hash_key                    = "ShortCode"
  deletion_protection_enabled = var.environment == "prod"

  attribute {
    name = "ShortCode"
    type = "S"
  }

  attribute {
    name = "UserId"
    type = "S"
  }

  global_secondary_index {
    name            = "UserIdIndex"
    hash_key        = "UserId"
    projection_type = "ALL"
  }

  ttl {
    attribute_name = var.ttl_attribute
    enabled        = true
  }

  point_in_time_recovery {
    enabled = var.point_in_time_recovery
  }

  server_side_encryption {
    enabled = true
  }

  tags = var.tags
}

# Outputs
output "users_table_name" {
  value       = aws_dynamodb_table.users.name
  description = "Users table name"
}

output "users_table_arn" {
  value       = aws_dynamodb_table.users.arn
  description = "Users table ARN"
}

output "urls_table_name" {
  value       = aws_dynamodb_table.urls.name
  description = "ShortUrls table name"
}

output "urls_table_arn" {
  value       = aws_dynamodb_table.urls.arn
  description = "ShortUrls table ARN"
}
