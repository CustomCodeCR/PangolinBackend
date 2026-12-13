# Changelog

## [1.4.1] - 2026-12-13 (candidate batch 60)

- Expose effective self scopes from the existing authenticated session endpoint; gate CMS editor actions and private previews using server permissions. Preserve API-side enforcement and existing component styles.
- Version bundled Vue frontend 1.2.0; extend CI fixture for effective self capabilities. Full independent editor view loading, actual-route and realtime tests pending.

## [1.4.0] - 2026-12-13 (candidate batch 60)

- Add nine endpoint-specific scopes for binary media, WebP maintenance, social publication and private Dhole catalog previews.
- Separate three action scopes for WebP apply and news/comment publication; guard live mutations and serialize edits/deletes against publication. Keep public reads and existing realtime notifications unchanged.
- Extend isolated PostgreSQL/HTTP tests to 45 capabilities, alias revocation and dry-run/apply separation. UI, actual-route tests and staging pending.

## [1.3.2] - 2026-12-13 (candidate batch 59)

- Allow independent archived quote and detail UI access without the active-list permission; guard list requests separately.
- Version bundled Vue frontend 1.0.0 → 1.1.0 and synchronize package lock metadata.

## [1.3.1] - 2026-12-13 (candidate batch 59)

- Gate user administration controls using additive server capability flags and test both purge alias requirements in the disposable HTTP fixture.
- Add frontend build validation to candidate CI.

## [1.3.0] - 2026-12-13 (candidate batch 59)

- Add 13 independent user and official quote administrative endpoint scopes, preserving legacy approval, quote protections and session revocation.
- Block restricted administrator creation/promotion or modification of other administrators; preserve previous grants and make archive purge require the common purge scope as well.
- Expose granular quote UI capabilities; add readiness probes and extend isolated authorization tests. Full frontend, realtime and staging verification pending.

## [1.2.1] - 2026-12-13 (candidate batch 58)

- Add isolated PostgreSQL and HTTP authorization tests for all 20 capabilities, role inheritance, user revocation and migration idempotency.

## [1.2.0] - 2026-12-13 (candidate batch 58)

- Add 13 endpoint-specific scopes for news, comments and media records; preserve role, session, validation and realtime controls.

## [1.1.0] - 2026-12-13 (candidate batch 58)

- Introduce seven endpoint scopes for site draft/publish/restore and itinerary writes, retaining admin/session and realtime checks.
- Seed existing admin role grants idempotently; add per-user overrides. Migration, UI, delegation and CI/staging validation pending. Do not promote.
