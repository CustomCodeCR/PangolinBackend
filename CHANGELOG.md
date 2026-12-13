# Changelog

## [1.2.1] - 2026-12-13 (candidate batch 58)

- Add isolated PostgreSQL and HTTP authorization tests for all 20 capabilities, role inheritance, user revocation and migration idempotency.

## [1.2.0] - 2026-12-13 (candidate batch 58)

- Add 13 endpoint-specific scopes for news, comments and media records; preserve role, session, validation and realtime controls.

## [1.1.0] - 2026-12-13 (candidate batch 58)

- Introduce seven endpoint scopes for site draft/publish/restore and itinerary writes, retaining admin/session and realtime checks.
- Seed existing admin role grants idempotently; add per-user overrides. Migration, UI, delegation and CI/staging validation pending. Do not promote.
