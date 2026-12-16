# T-159 · Prompts and models, read-only

| | |
|---|---|
| Status | Built, not merged |
| Issue | #337 |
| Owner | R |
| Screens | admin, ai-pipeline |
| Source | Rahul, 27 Nov 2026 (admin pages list); guardrails 5 and 6; needs T-148; S |

## What

Which prompt version and which model a server is running is only in the repo and the App Service settings. Add `/admin/prompts`:

- each prompt in `prompts/` with its ID, version header and what it's for;
- the model each one uses (from `Ai:Models:*`), and the speech settings;
- when it was last called on this server and with what verdict (from `AiCalls`, links to T-157 when built).

## Acceptance criteria

- Read-only; shows no keys.
- The prompt text itself isn't shown (version and purpose only), unless decided otherwise.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- API test that every file in `prompts/` is listed with its version; Vitest for the page.

## Notes

- 27 Nov 2026: proposed.
- 16 Dec 2026: built. `GET /api/admin/prompts` and the page. What each prompt is for is worded in the locale files, not in the prompt files: adding a line to a prompt file would count as changing it. Keys show only as set or not, with what a missing one stops. A8, A9 and A10 now have names in the AI call log and Under the hood too. No prompt was changed and no eval was run. Left: checking it in a browser, 360 px screenshots, axe, Monika's review of the strings.
