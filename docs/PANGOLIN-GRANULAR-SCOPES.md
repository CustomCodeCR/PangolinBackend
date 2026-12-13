# Pangolin — candidate batch 58

Local OTP/PostgreSQL authorization, not DholeAuth. Existing admins inherit twenty grants. Per-user overrides take precedence only for verified admins; anonymous/client/unknown scopes deny. Revoke by setting enabled=false; schema reapplication preserves explicit false rows. Runtime needs SELECT on the new tables, not DDL or grant mutation. Apply schema as owner before API rollout.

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
| GET | /api/admin/content/comments | pangolin.comments.view |
| POST | /api/admin/content/comments | pangolin.comments.create |
| PUT | /api/admin/content/comments/{id:guid} | pangolin.comments.edit |
| DELETE | /api/admin/content/comments/{id:guid} | pangolin.comments.delete |
| GET | /api/admin/content/news | pangolin.news.view |
| POST | /api/admin/content/news | pangolin.news.create |
| PUT | /api/admin/content/news/{id:guid} | pangolin.news.edit |
| DELETE | /api/admin/content/news/{id:guid} | pangolin.news.delete |
| GET | /api/admin/content/media/storage-status | pangolin.media.view-storage-status |
| GET | /api/admin/content/media | pangolin.media.view |
| POST | /api/admin/content/media | pangolin.media.create |
| PUT | /api/admin/content/media/{id:guid} | pangolin.media.edit |
| DELETE | /api/admin/content/media/{id:guid} | pangolin.media.delete |

## Test candidate

The disposable PangolinScopeHttpHarness exercises the actual scope filter and PostgreSQL grant lookups; it does not deploy or connect to real databases. Full production-route and realtime validation remains pending.
