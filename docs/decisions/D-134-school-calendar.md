# D-134 · A holiday asks for no register; one already taken stays

| | |
|---|---|
| Status | Accepted |
| Owner | Rahul (left to Claude, 17 Dec 2026) |
| Gate | T-163 |
| Screens | admin, T1-today, T6-week, P6-weekly-star |

## Decision

Holidays and breaks can be set ahead on `/admin/calendar`. What makes a day a school day then, and what happens to a register taken on a day that is marked a holiday afterwards?

## Recommendation

- **A day is a school day for a class when it has a register**, as before. On a holiday the app doesn't fetch or ask for one, so the ledger, missed lessons, the weekly star, return speed and the 6 pm job all skip the day with no rule of their own.
- **A register already taken stays, and the day counts for that class.** It says who was in school; deleting it could undo a missed lesson or a star that families already heard about. `/admin/calendar` says how many classes have one.
- **A class that has school anyway** (a make-up day) can: Today offers "My class has school today", and the register the teacher marks counts as on any day.
- The calendar is for every class on the server. Two holidays never share a day. Sundays and second Saturdays stay built in (`SchoolCalendar`, D-69).
- Catch-ups she has already approved still go at 6 pm on a holiday: they are about earlier lessons, and a family may have more time for them.
- The demo class keeps a register every day (D-84), with its "Demo only" note, and its Reset ignores the calendar: the story needs the days just before today.

## Notes

- 17 Dec 2026: built in T-163.
