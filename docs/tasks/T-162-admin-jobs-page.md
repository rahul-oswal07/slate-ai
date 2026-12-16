# T-162 · Jobs page: what the 6 pm job did and Run now

| | |
|---|---|
| Status | Built, not merged |
| Issue | #340 |
| Owner | R |
| Screens | admin, delivery |
| Source | Rahul, 27 Nov 2026 (admin pages list); FR-20, T-85, T-111 (holds), T-125; needs T-148; M |

## What

The evening send worker (`EveningSendWorker`) runs the 6 pm job, the weekly star and the delivery dispatcher, and the textbook import runs in the background; none of it can be seen. Add `/admin/jobs`:

- each job with last run, outcome (sent, held, skipped, failed counts) and next run;
- for tonight, per class: sent, or held and why (today's message being written, ready and not approved, lesson clip waiting; T-85, T-111) and until when;
- **Run now** per job, which runs the same code with the same rules (18:00 IST, approvals, consent).

## Acceptance criteria

- Run now never sends anything the 6 pm job wouldn't (guardrail 3 and the send filter hold); a second Run now sends nothing twice (unique keys).
- Times shown in IST.
- Write endpoints take `clientRequestId` and are idempotent.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- API tests with fakes: holds and reasons, Run now twice sends once.
- Vitest for the page.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. `GET /api/admin/jobs` and `POST /api/admin/jobs/{job}/run` (migration `JobRuns`). The worker's tick is now four named jobs run by `EveningSendWorker.RunJobAsync`; Run now calls the same method, and the two never overlap inside one server. Before the send time Run now does nothing and says so. Tonight's state per class comes from the plan and the schedule the 6 pm job uses (`EveningSender.PlanAsync`, `EveningSchedule.Next`), so the page and the job can't disagree. Left out: a Run now for the textbook import, which starts by itself on upload and already has Try again on `/admin/curriculum`; the page links there. Not done: browser check, 360 px screenshots, axe. Translations are drafts for Monika.
