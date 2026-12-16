# T-152 · Children roster: add, edit, move, remove and import a class list

| | |
|---|---|
| Status | Built, not merged |
| Issue | #330 |
| Owner | R |
| Screens | admin |
| Source | Rahul, 27 Nov 2026 (admin pages list); FR-15 child deletion (T-19); needs T-148; M–L |

## What

The class list comes only from the seed; `/admin/children` can change a family's numbers and the home language but not the child. Add to it:

- **Add child**: name, roll number, home language, numbers;
- **Edit**: name and roll number;
- **Move** to another class (from the next school day; past registers stay with the old class);
- **Remove**: deletes the child and everything about them, as `docs/database.md` "Delete behaviour" says (FR-15), after asking first;
- **Import a class list** from a CSV (roll number, name, home language, Number 1, Number 2): shows a preview with each row's problems before anything is saved.

## Acceptance criteria

- A roll number is unique in a class (`IX_Children_ClassId_RollNo`); a clash is refused with the row.
- Remove leaves no row for that child in any table (the Db test FR-15 / T-19 that CLAUDE.md asks for).
- A CSV with a bad row saves nothing until fixed or that row is skipped; a replayed import adds nobody twice.
- Children's names never go to Claude or Sarvam (guardrail 1); nothing here calls AI.
- Write endpoints take `clientRequestId` and are idempotent.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- Pure tests for the CSV parser and its row rules; API tests over `FakeApi`; Vitest for the page and the preview.
- Db suite: child deletion only (on the CLAUDE.md list).

## Notes

- 16 Dec 2026: built. `POST /api/admin/classes/{id}/children` and `…/import`, `PUT /api/admin/children/{id}`, `DELETE /api/admin/classes/{id}/children/{childId}` (the teacher's delete, already covered by `ChildDeleteDbTests`); no migration. **Differs from "What":** a move takes effect at once, not from the next school day, because a child has one class and a dated move needs a new column and a job; `[CONFIRM: Rahul]`. The "one per child" checks for catch-ups, evening messages and weekly stars now go by child, so a child moved mid-week gets no second one (checked on a local Postgres). Left as is: a child moved after the old class's message went, and marked absent in the new class the same day, still counts as a message to send on the new class's Today; none goes. A replayed import adds nobody twice, but its answer shows the rows as clashing. Not done: a run in the browser, screenshots and axe (Rahul tests later).
- 27 Nov 2026: proposed.
