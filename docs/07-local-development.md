# 07 - Local development

## Prerequisites

- Docker with Docker Compose
- Bash
- Optional: .NET 10 SDK
- Optional: Node.js 20+
- Optional: AWS CLI for backend bootstrap scripts

## Start the project

From the repository root:

```bash
cp .env.example .env
docker compose up --build -d
```

Open:

- Frontend: `http://localhost:3000`
- API health: `http://localhost:5000/health`
- LocalStack health: `http://localhost:4566/_localstack/health`

Docker Compose starts LocalStack, then the API and frontend wait for required services.

## Default local tables

LocalStack initializes:

- `url-shortener-dev-users`
- `url-shortener-dev-urls`

The Docker Compose override may set table names to `Users` and `ShortUrls`, depending on the active Compose configuration. Recreate the volume if tables or indexes change.

## Reset local state

```bash
docker compose down -v
docker compose up --build -d
```

This deletes local DynamoDB data in the LocalStack volume.

## Run services separately

**Backend**

```bash
cd backend
dotnet restore UrlShortener.sln
dotnet test UrlShortener.sln
dotnet run --project src/UrlShortener.Api/UrlShortener.Api.csproj
```

Configure DynamoDB endpoint and credentials through the environment or Docker Compose.

**Frontend**

```bash
cd frontend
npm ci
npm start
```

Set `REACT_APP_API_URL=http://localhost:5000`.

## Repository validation

```bash
./scripts/validation/validate.sh all
```

Validate one area:

```bash
./scripts/validation/validate.sh backend
./scripts/validation/validate.sh frontend
./scripts/validation/validate.sh terraform
./scripts/validation/validate.sh scripts
```

## Local debugging

```bash
docker compose logs -f api
docker compose logs -f frontend
docker compose logs -f localstack
docker compose ps
```

Do not copy real AWS credentials into `.env`. LocalStack uses test credentials only.
