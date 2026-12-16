# T-157 · AI call log with cost and failures

| | |
|---|---|
| Status | Built, not merged |
| Issue | #335 |
| Owner | R |
| Screens | admin, ai-pipeline |
| Source | Rahul, 27 Nov 2026 (admin pages list); CLAUDE.md (every call logged to `AiCall`); needs T-148; M |

## What

`/demo/ai` shows the demo story's calls. Add `/admin/ai-calls` over all of `AiCalls`:

- filters: day range, class, purpose (prompt ID), verdict, error;
- columns: time, purpose and prompt version, model, how long, tokens in and out, estimated cost, verdict (`valid`, `fallback:…`), error;
- totals per day and per purpose: calls, failures, fallbacks, cost.

Tokens and cost: record them in `AiCalls` if not there yet (migration); prices come from config, not code.

## Acceptance criteria

- Shows no prompt text, transcripts or names (the table holds none, and nothing is joined in).
- Cost is computed in code from config prices; a model without a price shows "no price".
- `docs/database.md` updated with any migration.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- Pure tests for the totals and cost; API tests with a fake store; Vitest for the page.

## Notes

- 27 Nov 2026: proposed.
- 16 Dec 2026: built. `GET /api/admin/ai-calls` and the page; a pure builder for cost and totals. Tokens were already logged except prompt-cache writes, which cost 1.25 times plain input, so those are now kept (migration `AiCallCacheWriteTokens`; older rows count 0, so their cost is a little low). A truncated call's tokens are kept too. Prices are in `Ai:Prices`, from Anthropic's price list on 16 Dec 2026, Haiku 5.5's higher price past 100,000 prompt tokens included. Sarvam bills by length, not tokens, so it has no price. The class filter goes by the children a call was about, as `AiCalls` has no class. Left: checking it in a browser, 360 px screenshots, axe, Monika's review of the strings.
