# PayLink

Bill-payment and wallet backend (university year-work project).

**Stack:** .NET 10, ASP.NET Core Controllers, EF Core, SQL Server, xUnit, Docker, GitHub Actions.

## Run

    cp .env.example .env
    docker compose up --build

Check it: http://localhost:8080/health should return `Healthy`.
(On Windows cmd use `copy .env.example .env`.)

## Test

    dotnet test

## Structure

- `src/` - API, Application, Domain, Infrastructure
- `tests/` - unit and integration tests
- `docs/` - requirements, design diagrams, ADRs, prompt log

## Team workflow

- Branch from `main`, open a pull request, a teammate reviews and merges.
- CI must be green before merging.