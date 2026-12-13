# Pangolin — candidate batch 58

Local OTP/PostgreSQL authorization, not DholeAuth. Existing admins inherit seven grants. Per-user overrides take precedence only for verified admins; anonymous/client/unknown scopes deny. Revoke by setting enabled=false; schema reapplication preserves explicit false rows. Runtime needs SELECT on the new tables, not DDL or grant mutation. Apply schema as owner before API rollout.

No grants UI/API yet; user-admin delegation, alternate routes, frontend/realtime and CI/staging remain blockers. Public reads unchanged. Do not promote.

| Method | Route | Scope |
|---|---|---|
| GET | /api/admin/content/site | pangolin.site.view |
| PUT | /api/admin/content/site/{key} | pangolin.site.edit-draft |
| POST | /api/admin/content/site/{key}/publish | pangolin.site.publish |
| POST | /api/admin/content/site/{key}/restore | pangolin.site.restore |
| POST | /api/admin/itinerarios | pangolin.itineraries.create |
| PUT | /api/admin/itinerarios/{id:guid} | pangolin.itineraries.edit |
| DELETE | /api/admin/itinerarios/{id:guid} | pangolin.itineraries.delete |
