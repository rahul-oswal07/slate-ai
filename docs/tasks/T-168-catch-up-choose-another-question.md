# T-168 · "Choose another question" for a catch-up's picture question

| | |
|---|---|
| Status | Built, not merged |
| Issue | #346 |
| Owner | R |
| Screens | T3-approve, P1-P4-catch-up |
| Source | Rahul, 27 Nov 2026 (teacher screens list); D-129 (gap in T3 status); S |

## What

Today's message lets her pick another picture question; a catch-up doesn't (D-129). Add **Choose another question** to the catch-up's learning check. Code picks the next question from the same lesson's candidates (picture scoring stays in code), and the approval clears, as with any edit.

## Acceptance criteria

- The new question is made and scored by code, never by AI.
- Changing it bumps the version and clears the approval (guardrail 3).
- The ledger scores the family's answer against the question that was sent.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- Pure tests for the next-question pick; API test that the approval clears; Vitest for the button.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. **Choose another question** on the Picture question section while the catch-up is ready or needs review. Code makes the next question from the lesson's own practice rule and works out the answer: same kind, other numbers, never the activity's sum, never an answer already written in the script, activity or note. Place value and biggest/smallest keep A3's sentence with the new numbers put in; a sentence with a number code doesn't know means no other question is offered.
- 17 Dec 2026: the new question is stored on the catch-up, at a new version with the approval cleared; once sent it can't change, so a family's answer is scored against the question they got. No migration and no AI call. Simpler, Shorter and Try again now write for the stored question; before, they worked the numbers out again and A3's sentence would have been about the first one.
- 17 Dec 2026: tried on a local Postgres with a throwaway catch-up and the fake AI: new version, same request again changes nothing, an older version gets 409, Simpler keeps the chosen question.
- Left: no Db test added (ask first). hi, kn, ta and te words are drafts for Monika. Not done: browser check, 360 px screenshots, axe.
