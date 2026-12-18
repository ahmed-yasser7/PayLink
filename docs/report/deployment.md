# PayLink Deployment Documentation

## 1. Overview

PayLink uses GitHub Actions for Continuous Integration (CI) and Continuous Deployment (CD).

The pipeline automatically builds, formats, tests, measures code coverage, builds Docker images, and deploys the application locally.

Deployment is performed using a self-hosted GitHub Actions runner installed on a Windows machine with Docker Desktop.

## 2. Deployment Architecture

The deployment infrastructure consists of:

- **GitHub Actions:** Orchestrates the CI/CD pipeline.
- **GitHub-hosted runners:** Execute build, formatting, testing, coverage, and Docker image-building jobs.
- **Self-hosted Windows runner:** Executes the deployment job on the local machine.
- **Docker Desktop:** Provides the local Docker engine.
- **Docker Compose:** Starts and manages the PayLink application containers.
- **SQL Server:** Provides the relational database.

## 3. CI/CD Workflow

The workflow is defined in `.github/workflows/ci.yml`.

It is triggered by pushes and pull requests.

### 3.1 Build and Test

The `build-test` job runs on `ubuntu-latest`.

It performs the following steps:

1. Checks out the repository.
2. Sets up the .NET SDK using `global.json`.
3. Restores project dependencies.
4. Verifies code formatting using `dotnet format`.
5. Builds the solution in Release configuration.
6. Runs automated tests against a SQL Server 2022 service container.
7. Generates code coverage reports for the Domain and Application projects.
8. Enforces a minimum line coverage threshold of 70%.
9. Uploads coverage reports as GitHub Actions artifacts.

### 3.2 Docker Image Build

The `docker` job runs after successful completion of `build-test`.

It builds Docker images for:

- PayLink API
- PayLink Mock Billers

Images are tagged using the Git commit SHA.

### 3.3 Deployment

The `deploy` job runs only when changes are pushed to the `main` branch.

It uses a self-hosted Windows runner rather than a GitHub-hosted runner.

The deployment process:

1. Checks out the latest repository version.
2. Uses the `DB_PASSWORD` GitHub Actions secret.
3. Sets the Docker Compose project name to `paylink`.
4. Runs Docker Compose to build and start the updated containers.
5. Checks the API health endpoint.
6. Attempts to restore the previous Docker images if the health check fails.

The deployment health endpoint is:

`http://localhost:8080/health`

The health check retries up to 30 times, with a five-second delay between attempts.

## 4. Self-Hosted Runner Setup

The deployment runner is installed on a Windows x64 machine.

Runner installation directory:

`C:\actions-runner`

The runner is configured at repository level through:

**GitHub Repository → Settings → Actions → Runners**

The runner is started using PowerShell:

```powershell
cd C:\actions-runner
.\run.cmd
```

The PowerShell window must remain open while the runner is expected to receive deployment jobs.

The machine must remain powered on, with Docker Desktop running and its Docker engine available.

When the runner is online and available, GitHub displays its status as **Idle**.

## 5. Deployment Verification

After deployment, the following checks are performed:

### GitHub Actions

Verify that the deployment workflow completes successfully.

### Docker Containers

Check the running containers using:

```powershell
docker compose ps
```

### Application Health

Send a request to:

`http://localhost:8080/health`

A successful HTTP response indicates that the API health endpoint is responding.

## 6. Rollback Strategy

The deployment workflow contains an automatic rollback attempt.

Before deployment, the script attempts to preserve the previous Docker image using the `previous` tag.

If the health check fails:

1. Deployment logs are displayed for troubleshooting.
2. The previous image tags are restored as `latest`.
3. Docker Compose is instructed to recreate the containers without rebuilding.
4. The deployment job exits with a failure status.

**Note:** The image tagging and Compose configuration must remain consistent for this rollback mechanism to work correctly. The rollback procedure requires validation against the actual Docker Compose configuration.

## 7. Required Configuration and Secrets

The deployment requires the following GitHub Actions repository secret:

| Secret | Purpose |
|---|---|
| `DB_PASSWORD` | Supplies the database password to the deployment environment. |

The database password must not be committed to the repository.

## 8. Operational Requirements

For successful local deployment:

- The Windows machine must be powered on.
- Docker Desktop must be running.
- The self-hosted GitHub Actions runner must be online.
- The runner must have access to the repository.
- The required GitHub Actions secrets must be configured.

If the runner is offline, deployment jobs will remain queued until a compatible runner becomes available.