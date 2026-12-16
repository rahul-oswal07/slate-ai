# T-205 · Template status from Meta on the setup check

| | |
|---|---|
| Status | Built, not merged |
| Issue | #383 |
| Owner | R |
| Screens | delivery, admin |
| Source | Rahul, 27 Nov 2026 (delivery list); extends T-156; S–M |

## What

Whether a template is approved, in review, paused or rejected, per language, is only on Meta's site. On the WhatsApp setup check (T-156), list each template the app uses, per language: Meta's status (from the Graph API's message templates endpoint), and whether the app will send it (config). Flag a language the app sends that Meta hasn't approved, and one approved that the app doesn't use.

## Acceptance criteria

- Read-only; uses the existing token; no secret shown.
- Cached for a few minutes so the page doesn't call Meta on every open.
- Works (with "can't reach Meta") when the token is missing or refused.

## How it's tested

- Unit tests with recorded Graph API responses; Vitest for the list.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. `GET /api/admin/whatsapp/templates` reads the account's templates from Meta (kept 5 minutes; 30 seconds after a failure) and compares them with the settings in code (`TemplateStatuses`). The page loads without waiting for Meta. It also names approved templates that the app doesn't know, such as the old `evening_absence_v1`.
- 17 Dec 2026: needs one new setting, `WhatsApp:BusinessAccountId` (not a secret), because Meta lists templates by account. The token also needs the `whatsapp_business_management` permission.
- 17 Dec 2026: tested with made-up answers in the shape Meta documents, not with Meta itself. Left: a look on staging once the ID is set, 360 px screenshots and axe; the new translations are drafts for Monika.
