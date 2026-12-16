# T-182 · "Was this helpful?" after Done

| | |
|---|---|
| Status | Built, not merged |
| Issue | #360 |
| Owner | R |
| Screens | P1-P4-catch-up, P5-todays-message, T6-week |
| Source | Rahul, 27 Nov 2026 (parent screens list); S |

## What

Nobody knows which catch-ups and today's messages families find useful. On Done, ask **Was this helpful?** with a yes or no. Counts per lesson show on Week for the teacher and on the admin side for the team. Counts only, never per family.

## Acceptance criteria

- One answer per link; a later tap replaces it; idempotent.
- Counts are computed in code; no family is named next to an answer.
- Optional: skipping it changes nothing.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- API tests; pure test for the counts; Vitest for the buttons.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. The answer is a nullable `Helpful` on the message's own row (`EveningMessages`, `CatchUpAssignments`, migration `HelpfulAnswers`), so there is one per link and it goes when the child's records go. `POST /api/p/{token}/helpful`; counts in `HelpfulCounts`; a card on Week and a page `/admin/helpful`.
- 17 Dec 2026: only links with a Done page ask: catch-ups and evening messages that carry today's message. The plain evening message and the lesson done inside the WhatsApp chat don't ask.
- 17 Dec 2026: "never per family" holds for what is shown, but when one child was away that day, "0 yes · 1 no" still tells the teacher whose family it was. `[CONFIRM: Rahul]` fine as it is, or hide a lesson's counts until three families have answered.
- 17 Dec 2026: checked against a local Postgres: yes, then no, then a replay of yes keeps no; both kinds are counted on Week and the admin page; a stopped family gets 409.
- 17 Dec 2026: left: 360 px screenshots and axe; the kn, te, ta and hi strings are drafts for Monika.
