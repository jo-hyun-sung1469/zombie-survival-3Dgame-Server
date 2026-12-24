# Security

## General Rules

- All critical logic runs server-side.
- All client inputs are treated as untrusted.
- Never read player identity from the request body — always use JWT claims.
- Avoid hardcoding secrets — JWT settings belong in configuration.

## Per-Domain Security Rules

### Auth
- Normalize and trim usernames before duplicate checks.
- Hash passwords with `PasswordHasher<AppUser>` — never store plaintext.
- Return `409 Conflict` for duplicate usernames, `401 Unauthorized` for bad credentials.
- Keep JWT secrets and issuer/audience in configuration, not source code.

### Inventory / Player / WeaponUpgrade
- There is no client save upload; gold, ownership, and stat levels change only through server-owned flows.
- Weapon and stat names are validated against the server catalog.
- Player ID comes from JWT claim only, never from the request body.

### Gacha
- RNG runs server-side only — never accept a client-supplied seed or result.
- Probability table is defined server-side and not exposed to the client.
- Every pull result is logged with player ID, item ID, and rarity.

### GameSession
- Wave progress comes from server-recorded Redis state and server time, not client-supplied values.
- Validate that a session belongs to the authenticated player.

### Reward
- Kill count, wave, and survival time are verified against Redis progress before any gold is granted.
- Reward claims are idempotent per session id.

### Zombie (planned)
- Difficulty tier and wave configuration must be server-defined; clients cannot override spawn parameters.

## Anti-Cheat Baseline

This server handles persistence and game state only — not real-time hit detection.
The following still applies:

- Do not accept gold, ownership, or stat levels as client-authored save state.
- Reject requests where the authenticated player claim is missing.
- Reject concurrent progression mutations through optimistic concurrency checks.
