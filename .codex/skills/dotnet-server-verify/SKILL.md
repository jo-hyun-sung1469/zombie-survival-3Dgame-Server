---
name: dotnet-server-verify
description: Verification workflow for this .NET game server. Use when validating changes, choosing build/test/run checks, or smoke-testing API behavior.
---

# .NET Server Verification

## Choose Verification Scope

- Any C# or project-file change: `dotnet build`, then `dotnet test`
- Endpoint, DI, or config/auth change: also start the server and smoke-test the affected endpoints
- Skill/doc-only change: check links, referenced paths, and `git diff --check`; no build needed

## Commands

```powershell
dotnet build
dotnet test .\zombie_survival-3Dgame_Server.Tests\zombie_survival-3Dgame_Server.Tests.csproj
dotnet run --project .\zombie_servival-3Dgame_Server\zombie_survival-3Dgame_Server.csproj
```

Note the folder is spelled `servival` while the csproj files are spelled `survival`.

## Smoke Test Guidance

- Use `zombie_servival-3Dgame_Server/zombie_servival-3Dgame_Server.http` for manual endpoint checks.
- Auth changes: register (with email code), login, and an authorized endpoint.
- Reward/session changes: start a session, report waves, claim the reward, and confirm a second claim is rejected.
- Redis-backed paths need a reachable Redis; say so if the smoke test could not exercise them.

## Reporting

- State exactly what was run and the discovered/passed test counts.
- If you only built and did not run the app or tests, say so.
- List behavior that still requires integration smoke testing.
