# T-183 · The child's recent lessons on one page

| | |
|---|---|
| Status | Built, not merged |
| Issue | #361 |
| Owner | R |
| Screens | P0-evening-message, P1-P4-catch-up, P5-todays-message |
| Source | Rahul, 27 Nov 2026 (parent screens list); M |

## What

Each message has its own link, so a family who lost one can't find it. From any of their links, add **Recent lessons**: the last 14 days of evening messages, today's messages, catch-ups and stars for this child, newest first, each with done or not done. Tapping one opens it.

## Acceptance criteria

- Shows only this child's messages that are still valid (not expired, family not stopped).
- Only approved content, as on the pages themselves (guardrail 3).
- A link can't be used to reach another child (the token decides the child).
- All new strings in en, kn, te, ta, hi.

## How it's tested

- API tests: only this child, only valid links; Vitest for the list.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. `GET /api/p/{token}/recent` and `?view=recent` on every page that still opens. What is listed is decided in `RecentLessons.For`: not expired, and a catch-up only while it is approved at its version (T-167's withdrawal drops it).
- 17 Dec 2026: "done or not done" shows only for a catch-up and for today's message with a picture question. The others have nothing to answer, and opens are never counted (D-20).
- 17 Dec 2026: an expired link gets 410 here too, so it can't lead to newer ones.
- 17 Dec 2026: `[CONFIRM: Rahul]` one link now reaches all of that child's recent messages. If a family forwards a link, the other person can open those too, and any new one sent while that link works. Before this, a link opened only itself.
- 17 Dec 2026: left: 360 px screenshots and axe; the kn, te, ta and hi strings are drafts for Monika.
