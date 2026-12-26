---
name: jwt-auth-flow
description: JWT authentication workflow for this project. Use when modifying registration, login, token claims, authorization attributes, or authenticated user lookup.
---

# JWT Authentication Flow

## Current Endpoints

Routes live in `Auth/AuthController.cs` (`api/auth`):

- `GET register/username-availability` (rate limited)
- `POST register/email-code`, `POST register/email-code/verify` (email verification, rate limited)
- `POST register`, `POST login` (anonymous, rate limited)
- `GET me` (authorized)

## Current Services

- `DbAuthService`: registration, email verification, and credential validation
- `JwtTokenService`: access-token generation
- `SmtpEmailSender` (`IEmailSender`): verification mail delivery

## Token Contract

The token currently includes:

- `sub`
- `unique_name`
- `ClaimTypes.Name`
- `ClaimTypes.Role`
- `"userId"`
- `"role"`

Controllers currently read:

- `User.FindFirst("userId")`
- `User.FindFirst("role")`
- `User.Identity?.Name`

If you rename or remove claims, update every consumer in controllers and any future services.

## Registration Rules

- Normalize username with `Trim()`.
- Reject duplicates case-insensitively.
- Hash passwords with `PasswordHasher<AppUser>`.
- Keep the duplicate-user path as `409 Conflict` unless a task explicitly changes API behavior.

## Login Rules

- Validate user existence and password hash.
- Return `401 Unauthorized` for invalid credentials.
- Keep JWT expiration based on `JwtOptions.ExpirationMinutes`.

## Authorization Rules

- Anonymous access only on the register/login/verification endpoints; each has a rate-limit policy from `RateLimitPolicyNames`.
- Endpoints using player identity must fail fast if `userId` claim is missing.
- When adding new authenticated endpoints, read identity from claims, not from client-supplied body fields.

## Configuration

JWT settings are bound from configuration through `JwtOptions`. Keep secrets and issuer/audience values in config, not source code.
