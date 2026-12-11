# 06 - API

The API is available through the API Gateway HTTP API endpoint or the local API at `http://localhost:5000`.

## Authentication

Protected endpoints require:

```http
Authorization: Bearer <jwt>
```

Obtain a token through `POST /api/auth/login`.

## Public endpoints

| Method | Path | Description |
| --- | --- | --- |
| `GET` | `/` | Basic API running message |
| `GET` | `/health` | Health check |
| `POST` | `/api/auth/register` | Register a user |
| `POST` | `/api/auth/login` | Authenticate and return a JWT |
| `POST` | `/api/url/create` | Create a short URL |
| `GET` | `/{code}` | Redirect to the original URL |

API Gateway sends these route groups to separate functions:

| Lambda function | Routes |
| --- | --- |
| Auth | `/api/auth/register`, `/api/auth/login`, `/api/auth/me` |
| URL Management | `/api/url/*` |
| Redirect | `GET /{code}` |

The root `/` and `/health` endpoints are only available on the URL Management function (not on Auth or Redirect).

## Protected endpoints

| Method | Path | Description |
| --- | --- | --- |
| `GET` | `/api/auth/me` | Return the current user |
| `GET` | `/api/url/user/all` | List URLs owned by the current user |
| `GET` | `/api/url/{code}/details` | Return URL details |
| `PUT` | `/api/url/{code}` | Update the target URL |
| `POST` | `/api/url/{code}/deactivate` | Deactivate a URL |
| `DELETE` | `/api/url/{code}` | Delete a URL |

## Registration

```bash
curl --fail --show-error \
  -H "Content-Type: application/json" \
  -d '{"username":"demo","password":"demo-password","email":"demo@example.com"}' \
  "$API_BASE_URL/api/auth/register"
```

Password length and required fields are validated by the API.

## Login

```bash
curl --fail --show-error \
  -H "Content-Type: application/json" \
  -d '{"username":"demo","password":"demo-password"}' \
  "$API_BASE_URL/api/auth/login"
```

The login response contains the JWT and expiration data.

## Create a short URL

```bash
curl --fail --show-error \
  -H "Content-Type: application/json" \
  -d '{"originalUrl":"https://example.com"}' \
  "$API_BASE_URL/api/url/create"
```

The response contains `shortCode` and `shortUrl`.

## Redirect

```bash
curl -i "$API_BASE_URL/<short-code>"
```

A valid code returns `302` with a `Location` header. Unknown codes return `404`.

## Error status

| Status | Typical meaning |
| --- | --- |
| `400` | Missing or malformed input |
| `401` | Missing or invalid bearer token |
| `404` | Resource or short code does not exist |
| `409` | Username registration conflict |
| `429` | API Gateway or application rate limit |
| `500` | Unexpected server/database failure |

## Route throttling

API Gateway configures route-specific limits:

| Route group | Rate | Burst |
| --- | ---: | ---: |
| Redirect | 5000/s | 10000 |
| Login | 5/s | 10 |
| Registration | 5/s | 10 |
| Short URL creation | 20/s | 40 |
| Default routes | 1000/s | 2000 |

These settings are configuration for demo traffic, not a substitute for abuse prevention at scale. The application also has a fixed-window rate limiter for selected routes.
