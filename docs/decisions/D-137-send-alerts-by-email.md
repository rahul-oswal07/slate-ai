# D-137 · Alerts about failed sends go by email

| | |
|---|---|
| Status | Accepted |
| Owner | Rahul (left to Claude, 17 Dec 2026) |
| Gate | T-201 |
| Screens | delivery, admin |

## Decision

T-201 left open whether the team hears about a failed evening by email or by push.

## Recommendation

- **Email, over SMTP.** It needs no app, no sign-up on each phone and no new package, and any mail provider works. Push would need a service worker, keys and a permission prompt on every phone.
- One cause gives one alert: after "token refused", that evening's failures raise nothing more.
- "Nothing sent" means something should have gone by 18:30 and didn't. A class whose teacher hasn't approved or confirmed isn't an outage, and neither is a demo server, where nothing goes to phones.
- The email is in English only. It goes to the team, not to teachers or families, so it has no keys in the locale files.
- It holds counts, a code and what to do. Never a name or a number.

## Notes

- 17 Dec 2026: built in T-201. The thresholds (more than 20%, at least 3 messages, 18:30) are settings, so they can change without a release.
