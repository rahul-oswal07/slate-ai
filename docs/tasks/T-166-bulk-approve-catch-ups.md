# T-166 · Approve the checked catch-ups together

| | |
|---|---|
| Status | Built, not merged |
| Issue | #344 |
| Owner | R |
| Screens | T3-approve |
| Source | Rahul, 27 Nov 2026 (teacher screens list); FR-08 (bulk approve only for packages she has played and ticked), D-70; S–M |

## What

With several catch-ups in a week she approves each one separately. Add **Approve N checked**: it approves together every catch-up she has played and ticked at its current version. A catch-up she hasn't checked isn't included, and the button says how many are left.

## Acceptance criteria

- The API approves only packages ticked at their current `ScriptVersion`; anything else in the request is refused, not skipped silently (guardrail 3).
- One request with `clientRequestId`; a replay approves nothing twice.
- Says which ones were approved and which weren't, and why.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- API tests: mixed ticked and unticked, a version changed after the tick, replay.
- Vitest for the button and its count.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built, with the design card's words. The Catch-ups tab has **Approve the N you checked**: the ready catch-ups she ticked at their current version, with a "Checked" mark on each card and how many are left to check. No extra confirm (D-57). They go after 6 pm, so each can still be withdrawn; "send now" stays on the catch-up itself.
- 17 Dec 2026: `POST /api/classes/{classId}/packages/approve` judges each one by the rule of a single approval and answers per catch-up: approved, changed, notReady or notFound. The screen names those not approved and says what to do. A replay approves nothing, also not one she withdrew meanwhile.
- 17 Dec 2026: her ticks are kept while the app is open, so opening another catch-up doesn't lose them; a reload or signing out forgets them. As with a single approval, "checked" means opened and ticked (D-28, D-57): the app doesn't require the audio to be played first.
- Left: no Db test added (ask first). hi, ta and te words are drafts for Monika, and so are the kn words the card doesn't have. Not done: browser check, 360 px screenshots, axe.
