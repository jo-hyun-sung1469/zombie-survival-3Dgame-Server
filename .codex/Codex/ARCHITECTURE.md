# Architecture

## Entry Point

`Program.cs` composes the HTTP pipeline, JWT auth, rate limiting, EF Core (MySQL), Redis session storage, and feature services. Read it for the current DI registrations instead of relying on a copied list.

## Domain Layout

Domain folders instead of shared `Controllers/` and `Services/` buckets. Current domains: `Auth`, `Player`, `Inventory`, `Firearm`, `WeaponUpgrade`, `Gacha`, `GameSession`, `Reward`, plus `Contracts/`, `Common/`, `Data/`, `Options/`.

```text
{Domain}/
|-- {Domain}Controller.cs
|-- I{Domain}Service.cs
|-- {Domain}Service.cs
`-- Models/            # only when the domain owns DB tables
```

## Flow

```text
HTTP Request -> Controller -> Domain Service -> GameDbContext / Options / Redis store -> Response DTO
```

- Controllers own routing, status codes, auth attributes, and model binding.
- Services own business logic and data coordination, and return result objects instead of HTTP types.
- Persistence models stay inside their domain under `Models/`; shared DTOs stay in `Contracts/{Domain}/`.

## Data Layer

- `GameDbContext` DbSets: `Users`, `SurvivalGameSessions`, `AuthVerificationCodes`, `PlayerSaveData`, `PlayerWeaponStates`, `PlayerStatUpgradeStates`, `FirearmDefinitions`.
- MySQL is the provider; startup applies committed EF Core migrations.
- In-game progress (KillZombies, ClearWave, SurvivalTimeSeconds) is stored in Redis Hashes keyed by player and session with a short TTL; reward-claim state is persisted in MySQL with a unique session id.

## Adding A New Domain

See `.codex/skills/aspnet-api-arch/SKILL.md`.
