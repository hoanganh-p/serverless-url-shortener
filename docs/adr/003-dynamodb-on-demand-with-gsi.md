# ADR 003: DynamoDB On-Demand Billing with Global Secondary Indexes

## Status
Accepted

## Context
URL Shortener needs two access patterns:
1. **Users table**: Lookup by `UserId` (PK), query by `Username` (unique)
2. **URLs table**: Lookup by `ShortCode` (PK), query all URLs by `UserId`

Options for billing:
1. **Provisioned**: Set RCU/WCU, auto-scaling policies
2. **On-Demand**: Pay per request, no capacity planning

## Decision
Use **On-Demand billing** with **Global Secondary Indexes (GSIs)**.

## Consequences

**Positive**
- **Zero capacity planning**: Handles unpredictable traffic spikes (viral URLs)
- **Pay for what you use**: Cost ~$1.25/million reads, $6.25/million writes
- **GSIs for access patterns**:
  - `UsernameIndex` on Users: Query by username (login, registration check)
  - `UserIdIndex` on URLs: Query user's URLs (profile page)
- **TTL support**: Terraform provisions a configurable TTL attribute; the application can opt in before writing expiration timestamps
- **Point-in-time recovery**: Enabled for prod (7-day free, then $0.10/GB/month)
- **Server-side encryption**: AES-256 at rest (free)

**Negative**
- **Higher per-request cost**: ~2.5x provisioned at steady high throughput
- **GSI cost**: Each GSI doubles write cost (write to base table + GSI)
- **No reserved capacity**: Can't use Savings Plans for DynamoDB

## Data Model

**Users Table**
| Attribute | Type | Purpose |
|-----------|------|---------|
| `UserId` (PK) | String | Partition key, UUID |
| `Username` | String | GSI `UsernameIndex` hash key (unique) |
| `Email` | String | Stored account attribute; uniqueness check is application-level |
| `PasswordHash` | String | Bcrypt hash |
| `Role` | String | "User" / "Admin" |
| `CreatedAt` | DateTime | ISO 8601 |
| `IsActive` | Boolean | Soft delete |
| `ExpiresAt` | Number | TTL epoch (optional) |

**URLs Table**
| Attribute | Type | Purpose |
|-----------|------|---------|
| `ShortCode` (PK) | String | 7-char base62, partition key |
| `OriginalUrl` | String | Target URL |
| `UserId` | String | GSI `UserIdIndex` hash key |
| `CreatedAt` | DateTime | ISO 8601 |
| `IsActive` | Boolean | Deactivate without delete |
| `TotalClicks` | Number | Analytics |
| `ExpiresAt` | Number | TTL epoch (optional) |

## Access Patterns
| Pattern | Table | Index | Query |
|---------|-------|-------|-------|
| Get user by username | Users | UsernameIndex | `Query(username=:u)` |
| Get user by ID | Users | PK | `GetItem(UserId=:id)` |
| Create user | Users | PK | `PutItem(condition: Username not exists)` |
| Get URL by code | URLs | PK | `GetItem(ShortCode=:code)` |
| List user's URLs | URLs | UserIdIndex | `Query(UserId=:id)` |
| Create URL | URLs | PK | `PutItem(condition: ShortCode not exists)` |
| Increment clicks | URLs | PK | `UpdateItem(ADD TotalClicks :inc)` |

## Cost considerations

The final DynamoDB charge depends on read/write request units, GSI replicated writes, storage, point-in-time recovery, and account Free Tier eligibility. Confirm estimates with the AWS Pricing Calculator for the project’s measured traffic instead of publishing a fixed long-term estimate.

## References
- [DynamoDB On-Demand](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/HowItWorks.ReadWriteCapacityMode.html#HowItWorks.OnDemand)
- [GSI Best Practices](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/GSI.html)