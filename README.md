# PayLink

PayLink is a company in Egypt, similar to Fawry or Vodafone Cash. Bill-payment and wallet backend Customers pay electricity, water, mobile and internet bills from a digital wallet; PayLink holds the money, calls the biller, and captures or releases the hold depending on the answer.

## Stack 
.NET 10, ASP.NET Core Controllers, EF Core, SQL Server, xUnit, Docker, GitHub Actions.

## Run

    cp .env.example .env
    docker compose up --build

Check it: http://localhost:8080/health should return `Healthy`.
(On Windows cmd use `copy .env.example .env`.)

`docker compose up` starts three services:

| Service | What it is |
|---|---|
| `db` | SQL Server |
| `api` | The PayLink backend (port 8080) |
| `mock-billers` | Fake ElectroCo, AquaCo and TopUpNet servers that can be told to fail (see `docs/mock-billers.md`) |

## Test

    dotnet test

The SQL Server integration tests are **skipped** unless a database connection is set. To run them
locally, start a SQL Server and set the connection string in the same terminal:

    docker run -d --name paylink-sql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD=<any local password> \
      -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
    export PAYLINK_TEST_CONNECTION_STRING="Server=localhost,1433;User Id=sa;Password=<same password>;TrustServerCertificate=True"
    dotnet test

On an Apple Silicon Mac add `--platform linux/amd64` to `docker run`. CI starts its own SQL Server
and always runs these tests.

## Structure

- `src/` - API, Application, Domain, Infrastructure (modular monolith), plus the mock billers
- `tests/` - unit tests, integration tests (SQL Server), mock biller tests
- `docs/` - requirements, design diagrams, ADRs, design patterns, prompt log

Modules: Accounts and Wallet, Biller Catalog, Payment Processing, Biller Integration,
Fees and Commissions, Notifications, Fraud Checks, Reconciliation.

## Documentation

| Topic | Where |
|---|---|
| Requirements, decisions and known gaps | `docs/requirements.md` |
| UML diagrams (PlantUML) | `docs/design/` |
| Architecture decision records | `docs/adr/` |
| Design pattern notes | `docs/patterns/` |
| Mock billers and how to make them fail | `docs/mock-billers.md` |
| AI prompt log | `docs/prompt-log.md` |

## Team workflow

- Branch from `main`, open a pull request, a teammate reviews and merges.
- CI must be green before merging.