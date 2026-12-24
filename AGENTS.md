# Zombie Survival Game Server

**한국어로 답변해주시길 바랍니다**

## Project Overview

ASP.NET Core Web API server for a 3D zombie survival game.
Players fight off zombies coming from all directions. The server handles authentication, player progression, inventory, gacha, game session state, rewards, and zombie difficulty.

## Source Of Truth

- The runnable server project is [`zombie_servival-3Dgame_Server/`](./zombie_servival-3Dgame_Server).
- Codex-facing docs and skills live under [`.codex/`](./.codex).
- When instructions conflict, prefer the actual C# project structure and source files.

## Project Structure

```text
zombie_servival-3Dgame_Server/
|-- Auth/               # Registration with email code, login, JWT issuance
|-- Player/             # Character stats, in-game stat upgrades
|-- Inventory/          # Gold, weapons owned, save data read
|-- Firearm/            # Firearm catalog and stats
|-- WeaponUpgrade/      # Weapon enhancement
|-- Gacha/              # Roulette, probability, reward grant
|-- GameSession/        # Session start, wave progress (Redis), retention cleanup
|-- Reward/             # Reward calculation and idempotent claim
|-- Common/             # ProblemDetails, exception handlers, rate-limit policy names
|-- Contracts/          # Domain request/response DTOs
|-- Data/               # EF Core DbContext, catalog seeder
|-- Options/            # Configuration binding types
`-- Program.cs          # DI, auth, EF Core, OpenAPI pipeline
```

## Tech Stack

- .NET 10 ASP.NET Core Web API
- EF Core with MySQL (Pomelo)
- Redis (StackExchange.Redis, Sentinel in deployment) for in-game session progress
- MailKit SMTP for registration email codes
- ASP.NET Core rate limiting on auth endpoints
- JWT Bearer authentication
- `PasswordHasher<TUser>` for password hashing
- OpenAPI in development

## Commands

- Build: `dotnet build`
- Test: `dotnet test .\zombie_survival-3Dgame_Server.Tests\zombie_survival-3Dgame_Server.Tests.csproj`
- Run: `dotnet run --project .\zombie_servival-3Dgame_Server\zombie_survival-3Dgame_Server.csproj`
- Smoke test: use `zombie_servival-3Dgame_Server/zombie_servival-3Dgame_Server.http`
- Note: the project folder is spelled `servival`, but the csproj files are spelled `survival`.

## Architecture Conventions

- Modular monolith: one domain per folder, all inside a single project.
- Flow: `Controller -> Service -> DbContext`.
- Controllers handle HTTP concerns only: routing, auth attributes, status codes, model binding.
- Services contain business rules and database coordination.
- DTOs go in `Contracts/{Domain}/`. Domain models live under `{Domain}/Models/`.
- Pass `CancellationToken` through all async controller and service methods.
- Use constructor injection everywhere.
- When adding a new domain: create the folder, add controller + service + models, register in `Program.cs`.

## Authentication Rules

- JWT Bearer configured in `Program.cs`.
- Claims consumed by controllers: `userId`, `role`, `ClaimTypes.Name`.
- If claim names change in token generation, update every `User.FindFirst(...)` consumer.
- Registration returns `409 Conflict` for duplicate usernames.
- Login returns `401 Unauthorized` for invalid credentials.
- Never trust a client-supplied player identifier; always read from JWT claims.

## Persistence Rules

- MySQL via `GameDbContext`.
- `Database.MigrateAsync()` at startup; schema changes require an EF Core migration.
- `PlayerSaveData` owns `PlayerWeaponState` and `PlayerStatUpgradeState` through cascade delete.
- In-game progress lives in Redis; reward-claim state (unique `SessionId`) lives in MySQL.
- New entities go in the owning domain's `Models/` folder and are registered in `GameDbContext`.

## Domain Status

| Domain | Status |
|--------|--------|
| Auth | 완료 |
| Inventory | 완료 |
| Firearm | 완료 |
| WeaponUpgrade | 완료 |
| Player | 완료 |
| Gacha | 완료 |
| GameSession | 완료 (Redis 진행 기록) |
| Reward | 완료 (Redis 검증 연동) |
| Zombie | 계획됨 (폴더 없음) |

## Practical Notes

- Automated tests live in `zombie_survival-3Dgame_Server.Tests/`; verification also includes endpoint smoke tests.
- Avoid hardcoding secrets; JWT settings belong in configuration.
- Minimal comments only where logic is not obvious.

## Harness Decision Guardrails

- Follow [project-change-plan](./.codex/skills/project-change-plan/SKILL.md) only when the user asks to read or check `project_changes.md` (including `project_change`). Do not start this workflow merely because the files exist or a general development or `change_planning.md` request is made.
- Create or update `change_planning.md` only after actually reading and verifying `project_changes.md` in the current task in response to that check request. If requirements are missing or empty, tell the user to write them first and leave the plan file untouched. Honor an explicit instruction to skip the planning file for the current task.
- Before changing code, inspect the relevant files and current git state first.
- Before making a sudden or unplanned code change, or introducing a new implementation direction, do not decide on behalf of the developer; present exactly three meaningful implementation options, mark one as `(Recommended)`, and wait for the developer's choice.
- If it is unclear whether a code change is expected, treat it as requiring developer choice instead of making a judgment call.
- Ask for user choice only for decisions that materially change the outcome, such as implementation direction, risky security behavior, commit scope, or commit message.
- When user input is needed, present exactly three meaningful options and mark one as `(Recommended)`.
- Limit decision conversations to 25 turns for important decisions and 15 turns for minor decisions.
- If the turn limit is reached, summarize the options, choose the recommended safe default, and continue unless user input is strictly required.
- Do not ask about facts that can be discovered from the repository or tooling.
- Keep unrelated worktree changes out of commits unless the user explicitly chooses to include them.
- When committing, split changes into logical commits instead of putting all current changes into one commit, and make each commit message describe its own change.
- Keep a quick-view change summary in `.codex/change-summaries/CHANGE_SUMMARY.md` when harness, workflow, or multi-file implementation changes are made.
- The summary file should list the date, purpose, changed areas, verification, and any remaining user decisions.
- Write change summary content in Korean.

## Custom Skills

Skills in `.codex/skills/`:

- `project-change-plan`: check `project_changes.md` on user request, prompt for missing requirements, and write `change_planning.md` only after checking the requirements
- `aspnet-api-arch` / `csharp-game-arch`: domain structure, controller/service/DTO rules
- `jwt-auth-flow`: claims, registration, login rules
- `player-save-flow`: save/load semantics, mapping rules
- `efcore-mysql-persistence`: entity config, query rules
- `dotnet-server-verify`: build, test, and smoke test workflow
- `test-guide`, `code-review`, `security-checklist`, `performance-review`: test conventions and review checklists
- `commit`, `pr-draft`, `resolve-pr-comments`: git and PR workflow

Agents live in `.codex/agents/*.toml` (`_catalog/` holds one-line descriptions). Hooks in `.codex/hooks/` are wired through `.codex/hooks.json` and run only in Codex-style hosts.
