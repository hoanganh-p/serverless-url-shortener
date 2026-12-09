# Backend tests

## Unit tests

Run the backend build and unit tests from the repository root:

```bash
./scripts/validate.sh backend
```

## API and DynamoDB integration tests

The integration test project uses ASP.NET Core's in-memory test server for API tests and LocalStack for DynamoDB repository tests. Start LocalStack from the repository root:

```bash
docker compose up -d localstack
```

Then run the integration test project with LocalStack test credentials:

```bash
AWS_ACCESS_KEY_ID=test \
AWS_SECRET_ACCESS_KEY=test \
AWS_DEFAULT_REGION=us-east-1 \
DYNAMODB_ENDPOINT_URL=http://localhost:4566 \
dotnet test backend/tests/UrlShortener.IntegrationTests/UrlShortener.IntegrationTests.csproj \
  --collect "XPlat Code Coverage"
```

The DynamoDB tests create and delete a uniquely named test table. They do not use the AWS account configured on the machine.
