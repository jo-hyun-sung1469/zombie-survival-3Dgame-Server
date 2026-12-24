---
name: aspnet-api-arch
description: Architecture and coding conventions for this ASP.NET Core game server. Use when adding or changing controllers, services, DTO contracts, dependency injection, options, domain folders, or request/response flow.
---

# ASP.NET API Architecture Guide

## Domain Structure

Each feature lives in its own domain folder under `zombie_servival-3Dgame_Server/`. The folder list in `AGENTS.md` is the source of truth; check the actual tree before assuming a domain exists.

```text
{Domain}/
- {Domain}Controller.cs
- I{Domain}Service.cs
- {Domain}Service.cs
- Models/        # persistence entities when the domain owns DB tables
```

- DTOs go in `Contracts/{Domain}/`.
- Cross-cutting HTTP/exception helpers go in `Common/`.
- Configuration-bound classes go in `Options/` (validators in `ServerOptionsValidators.cs`).

## Preferred Flow

`Controller -> Service -> DbContext, Options, or a domain store (e.g. IPlayerSaveDataStore, IGameSessionProgressStore)`

- Controllers: routing, auth attributes, status codes, model binding only.
- Services: business rules, validation coordination, persistence access. Never return HTTP-specific types.
- Services return result objects/status enums (e.g. `RewardClaimResult`, `GachaPullStatus`); controllers map them to HTTP codes.

## Controller Rules

- Use `[ApiController]`, constructor injection, explicit stable routes.
- Accept `CancellationToken` in async actions and pass it through.
- Use `ActionResult<T>` when returning multiple status codes.
- Read player identity from JWT claims (`userId`), never from the request body.

## Service Rules

- One service per domain area; keep services stateless.
- Keep token creation in `JwtTokenService` and auth logic in `DbAuthService`.
- Prefer `IOptions<T>` for tunable catalogs (gacha odds, firearm stats, weapon upgrade, player stats).
- Put cross-domain shared lookups behind small interfaces.

## DTO And Naming Rules

| Suffix | Purpose | Mutability |
|--------|---------|------------|
| `*Request` | Client input | Mutable or init-only; validation attributes where appropriate |
| `*Response` | Server output | `init` only |

- Preserve response shape unless the task explicitly asks for an API contract change.
- Request DTOs must not carry privileged fields (`PlayerId`, `UserId`, `Role`, result/reward IDs, server-owned costs).
- Public types `PascalCase` (enums follow the existing `PascalCase` members). Async methods use the `Async` suffix; no `async void`.
- Nullable reference types are enabled; avoid `!`.
- Use structured logging placeholders, not string interpolation: `logger.LogWarning("... {PlayerId}", id)`.
- Comments only where logic is not obvious.

## Adding A New Domain

1. Create the domain folder with controller, service interface, and service implementation.
2. Add DTOs under `Contracts/{Domain}/`.
3. Register the service (and bind any options) in `Program.cs`.
4. Add entities in `{Domain}/Models/`, register them in `GameDbContext`, and add an EF Core migration only if the domain persists data.
5. Add focused tests in `zombie_survival-3Dgame_Server.Tests/{Domain}/`.

## `Program.cs` Rules

- Register all feature services and options here; keep auth, rate limiting, controllers, DbContext, Redis, and OpenAPI setup centralized.
- Every new service must be wired in `Program.cs` immediately.
