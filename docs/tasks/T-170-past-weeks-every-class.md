# T-170 · Past weeks on Missed, Back today and Week for every class

| | |
|---|---|
| Status | Built, not merged |
| Issue | #348 |
| Owner | R |
| Screens | T4-missed-lessons, T5-back-today, T6-week |
| Source | Rahul, 27 Nov 2026 (teacher screens list); T-134, D-120 (past days, demo class only behind an admin switch); S–M |

## What

Only the demo class can step back a week, and only with the admin switch on. A real teacher can't look at last week's Missed, Back today or Week. Give every class the `◀ Week of … ▶` arrows on those three screens, **read-only**: looking back never writes.

Today's step back a day stays demo-only, because it writes that day.

## Acceptance criteria

- Any class can step back to the first week with a register, and not past the current week.
- In a past week nothing can be written (buddy ticks, pacing answer); the API refuses too.
- The demo's own past-day switch behaves as today.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- API tests for a past week, read-only; Vitest for the arrows on each screen.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. Every class has `◀ Week of … ▶` on Missed, Back today and Week, from its first week with a register to this week; a class still in its first week sees no arrows. The week is in the URL (`?week=`), not stored, so tapping the tab goes back to this week and Today, Lesson and Approve never change.
- 17 Dec 2026: what a past week shows. Missed: that week's children and lessons, with each lesson's status as it is now, so she sees where it ended; the child's own page shows the same week, without Delete. Back today: every card of that week with the day the child came back and her ticks. Week: that week's numbers, stars, and the recap choice she made.
- 17 Dec 2026: read-only in the API too: a buddy tick or a recap choice for a past week is 400. New: `GET …/ledger?week=`, `firstWeekOf` on the ledger, `GET …/buddy-cards/week/{date}`. The demo class with the past-day switch on (T-134) keeps its own arrows and can still write; with the switch off it looks back like any class.
- 17 Dec 2026: tried on a local Postgres (first week, a refused recap choice, a future week).
- Left: children are the class's children now, so one who left or moved away is missing from past weeks. hi, kn, ta and te words are drafts for Monika, and the arrows have no design card. Not done: browser check, 360 px screenshots, axe.
