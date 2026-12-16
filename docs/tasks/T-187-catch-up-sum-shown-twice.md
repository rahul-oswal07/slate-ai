# T-187 · Fix: the catch-up's question shows the sum twice

| | |
|---|---|
| Status | Built, not merged |
| Issue | #365 |
| Owner | R |
| Screens | P1-P4-catch-up |
| Source | Rahul, 27 Nov 2026 (parent screens list); known gap in P1-P4 status; S |

## What

The catch-up's question shows the sum twice: once in A3's sentence and once as "103 + 463 = ?" under it. Show it once. Keep the line made by code and take the sum out of the sentence, or show the sentence without its sum.

## Acceptance criteria

- The sum shows once, and it's the one made by code (guardrail 4).
- If the prompt changes: bump its version and include an eval run (guardrail 6).

## How it's tested

- Failing test first (bug fix rule), then the fix; Vitest for the question step.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: fixed, tests first, without a prompt change or an eval run. For a sum, an expanded number or a single number the family reads the app's own line ("{child}, tap the right picture") and the sum code made; A3's sentence only repeated it. Place value ("4 in 347") and biggest/smallest keep A3's sentence, because the numbers alone don't say what is asked.
- 17 Dec 2026: Approve now shows the question as the family reads it: that sentence was never shown to her, and biggest/smallest read "246 · 642 · 624 = ?".
- Left: A3 still writes a sentence for every question (dropping it from the prompt needs a version bump and an eval run). Not done: browser check, 360 px screenshots, axe.
