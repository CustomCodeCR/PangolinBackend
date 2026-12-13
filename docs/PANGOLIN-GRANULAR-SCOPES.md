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

## Batch 59 — administration

| GET | /api/admin/users | pangolin.users.view |
| POST | /api/admin/users | pangolin.users.create |
| PATCH | /api/admin/users/{id:guid} | pangolin.users.edit |
| DELETE | /api/admin/users/{id:guid} | pangolin.users.delete |
| GET | /api/admin/quotes/official/permissions/me | pangolin.quotes.view-permissions |
| GET | /api/admin/quotes/official | pangolin.quotes.view |
| GET | /api/admin/quotes/official/{id:guid} | pangolin.quotes.view-detail |
| DELETE | /api/admin/quotes/official/{id:guid} | pangolin.quotes.archive |
| PUT | /api/admin/quotes/official/{id:guid}/review | pangolin.quotes.edit |
| PUT | /api/admin/quotes/official/{id:guid}/authorization | pangolin.quotes.authorize |
| GET | /api/admin/quotes/official/archived | pangolin.quotes.view-archived |
| DELETE | /api/admin/quotes/official/archived/{id:guid} | pangolin.quotes.purge-archived |
| DELETE | /api/admin/quotes/official/{id:guid}/purge | pangolin.quotes.purge |

The archived purge endpoint additionally requires `pangolin.quotes.purge` to avoid alias bypass. Existing explicit Dhole approval is still required. Administrator account creation/promotion/modification requires all catalog scopes and, for an existing target with historical approval, the actor's explicit approval entitlement. This conservative rule is not a replacement for future role delegation and administration UI. Existing public/customer quote routes are unchanged. CI/staging and full realtime verification pending.

## Batch 60 — multimedia and integrations

| Method | Route | Scope |
|---|---|---|
| POST | /api/admin/content/media/upload | pangolin.media.upload; also pangolin.media.create |
| GET | /api/admin/content/media/{id:guid}/file | pangolin.media.view-file |
| GET | /api/admin/content/media/inventory | pangolin.media.view-inventory |
| POST | /api/admin/content/media/{id:guid}/webp-backfill | pangolin.media.webp-backfill |
| PUT | /api/admin/content/facebook-video | pangolin.social.facebook.edit; also pangolin.site.edit-draft, pangolin.site.publish |
| PUT | /api/admin/content/instagram-reel | pangolin.social.instagram.edit; also pangolin.site.edit-draft, pangolin.site.publish |
| GET | /api/dhole/quote-location-preview | pangolin.integrations.view-location-preview |
| GET | /api/dhole/quote-equipment-preview | pangolin.integrations.view-equipment-preview |
| GET | /api/admin/dhole/lookup-catalogs/{catalog} | pangolin.integrations.view-lookup-catalog |

Additional action capabilities (not additional endpoints): `pangolin.media.webp-backfill-apply` for Apply=true; `pangolin.news.publish` and `pangolin.comments.publish` for create-published and any edit/delete affecting published content. Existing base permissions remain required. Published row edits/deletes are serialized with PostgreSQL row locks. Public routes unchanged. Frontend capability controls and full actual-route/realtime tests pending.
