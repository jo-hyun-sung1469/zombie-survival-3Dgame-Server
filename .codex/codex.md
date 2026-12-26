# Zombie Survival Game Server

3D Survival + RPG + Gacha | ASP.NET Core Web API (.NET 10)

`AGENTS.md` is the source of truth for structure, rules, and guardrails. This file is a quick reference for agents; if it conflicts with `AGENTS.md` or the source tree, trust those.

## Quick Start

```bash
dotnet build
dotnet test .\zombie_survival-3Dgame_Server.Tests\zombie_survival-3Dgame_Server.Tests.csproj
dotnet run --project .\zombie_servival-3Dgame_Server\zombie_survival-3Dgame_Server.csproj
```

The folder is spelled `servival`; the csproj files are spelled `survival`.

## Current Endpoints

| Domain | Endpoints | Status |
|--------|-----------|--------|
| Auth | `api/auth`: `register/username-availability`, `register/email-code`, `register/email-code/verify`, `register`, `login`, `me` | 구현됨 |
| Inventory | `GET api/player-data/me` | 구현됨 |
| Player | `GET api/player/stats/me`, `POST api/player/stats/upgrades` | 구현됨 |
| Firearm | `GET api/firearms`, `GET api/firearms/{weaponName}` | 구현됨 |
| WeaponUpgrade | `POST api/weapon-upgrades/{weaponName}` | 구현됨 |
| Gacha | `GET api/gacha/pool`, `POST api/gacha/pull` | 구현됨 |
| GameSession | `POST api/game-sessions`, `POST api/game-sessions/{sessionId}/waves`, `GET api/game-sessions/{sessionId}` (Redis progress) | 구현됨 |
| Reward | `POST api/rewards/survival` | 구현됨 |
| Zombie | Wave difficulty scaling | 계획됨 (폴더 없음) |

## Data And Security

- MySQL through `GameDbContext`; startup applies committed EF Core migrations (`Database.MigrateAsync()`).
- Redis (with Sentinel in deployment) holds in-game session progress; MySQL holds reward-claim state.
- JWT Bearer auth; controllers read identity from the `userId` claim, never from request bodies.

## Notes

- Targets `net10.0`.
- Supporting docs, hooks, agents, and skills live under `.codex/`.
