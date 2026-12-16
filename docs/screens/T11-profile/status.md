# T11 Profile · status

What works today and what doesn't. No dated notes here: those go in the task's file ([`docs/tasks/`](../../tasks/README.md)).

Spec: [`spec.md`](spec.md)

## Built

- Profile at `/profile`: name, phone with the last 4 digits only, class as grade and medium (T-109).
- Reached from the profile menu in the header on every teacher screen; links back to Today, and Today stays the active tab (T-109).
- The data comes with `GET /api/me` (`phoneLast4`, `grade`, `medium`), so the screen also shows offline (T-109).
- The class row reads like the header's class line (`classLine`): grade, medium and, when the server sends it, the main teacher's class (T-135).
- **Change PIN** (T-174): the current PIN and the new one twice; her other phones are signed out, this one stays. Five wrong current PINs lock it and sign-in for 15 minutes. Teachers of the demo class see that only an admin changes it (D-135).

## Known gaps and drafts

- No design card.
- Her name and phone can't be changed here; an admin does it on `/admin/teachers`.

## Open tasks

Task files that name this screen:

```bash
grep -l "^| Screens | .*T11-profile" docs/tasks/[TM]-*.md
```
