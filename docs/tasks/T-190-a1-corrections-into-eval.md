# T-190 · Teachers' corrections into the A1 eval by script

| | |
|---|---|
| Status | Built, not merged |
| Issue | #368 |
| Owner | R |
| Screens | ai-pipeline, T2-lesson-confirm |
| Source | Rahul, 27 Nov 2026 (AI list); T-102; ai-pipeline status gaps; pairs with T-158; S |

## What

Teachers' corrections of A1 are saved (`LessonFeedback`, T-102), but they reach `evals/cases/a1-lesson-mapping.json` only by hand. Add a script that reads `GET /api/admin/lesson-feedback` from a server (or T-158's download) and merges the new cases into the file, without duplicates. It's a dry run unless `--apply`.

Also close the known gap: a **Change** after confirming saves no case, because A1's match is gone by then. Keep A1's match with the lesson so a Change can still be saved as a case.

## Acceptance criteria

- Running it twice adds nothing the second time.
- A merged case has no name, transcript or audio, only what the endpoint gives (guardrail 1).
- A Change after confirming saves a case with outcome `replaced`.
- `evals/README.md` says how to run it.

## How it's tested

- Pure tests for the merge (duplicates, new cases); API test for the Change case.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. `scripts/merge-lesson-feedback.mjs` reads a server's cases (or the page's Download) and adds A1's mistakes (`edited`, `replaced`) to the A1 case file; dry run unless `--apply`. The merge itself is pure, in `scripts/lib/a1-cases.mjs`, with `node --test` tests that `verify.sh` now runs.
- 17 Dec 2026: a Change after confirming **updates** the note's case instead of adding a second one: two cases with the same words and different answers would contradict each other in the eval. A1's match is already kept in `LessonFeedback`, so there is no new column and no migration.
- 17 Dec 2026: tried on a local Postgres with the fake AI: note, confirm, Change, then the script against that server (dry run, apply, apply again).
- Left: run it against the real server once teachers have corrected something, then the A1 eval with the new cases (credits). A lesson confirmed before T-102 has no case to correct. The Db suite has no test for the update (the suite is kept small; ask before adding).
