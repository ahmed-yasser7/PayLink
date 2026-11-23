# Prompt Log

| Date | Author | Stage | Tool and model | Prompt | Summary of answer | Verdict and why |
|------|--------|-------|----------------|--------|-------------------|-----------------|
| 2026-11-23 | Ahmed | Requirements | Claude | "Take a while reading the assignment so we can talk about it" + brief PDF | Summarized the brief, listed Phase 1 DevOps tasks, noticed numbers were missing from the extracted PDF text | Accepted: the missing numbers were real, so I check the original PDF |
| 2026-11-23 | Ahmed> | DevOps | Claude | "I need you to create the folder layout" (pasted our layout) | Gave dotnet commands to create the solution and project references | Accepted: it ran and built |
| 2026-11-23 | Ahmed | DevOps | Claude | "Create Docker files and docker-compose.yml" | Gave Dockerfile, compose with SQL Server healthcheck, .env.example | Accepted: after I created .env, both containers started |
| 2026-11-23 | <name> | DevOps | Claude | (same Docker request) | Dockerfile set ASPNETCORE_URLS=8080 | Fixed: .NET 10 image already uses 8080, so logs showed an HTTP_PORTS warning. <only write this if you really fixed it> |
| 2026-11-23 | Ahmed | DevOps | Claude | "Create ci.yml" | Gave workflow: restore, format, build, test, coverage, docker build | Accepted: after pushing to GitHub, Action tab ran the CI workflow and worked. |