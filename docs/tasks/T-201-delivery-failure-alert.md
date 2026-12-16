# T-201 · An alert when an evening's sends fail

| | |
|---|---|
| Status | Built, not merged |
| Issue | #379 |
| Owner | R |
| Screens | delivery, admin |
| Source | Rahul, 27 Nov 2026 (delivery list); works with T-162 (jobs) and T-200 (statuses); S–M |

## What

If WhatsApp fails one evening (expired token, template paused, Meta down), nobody knows until a teacher hears from a family. Send an alert to the team when, for a server's evening:

- more than a set share of messages failed, or
- nothing has gone by 18:30 IST on a day with absent children, or
- the access token is refused.

The alert goes by email or push (decide which), with counts and the first error, and never with names or numbers.

## Acceptance criteria

- At most one alert per kind per evening per server.
- Thresholds and recipients from config; secrets from the environment.
- The jobs page (T-162) shows the alert that went.

## How it's tested

- Pure tests for "should alert"; unit test with a fake sender.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built, by email (D-137). The rules are pure (`SendAlertRules`); the worker checks them after each minute's run; `SendAlerts` (migration of the same name) keeps at most one per evening and kind. The jobs page lists the last week's. Settings in `docs/whatsapp-setup.md` §6.
- 17 Dec 2026: two things were added to the task's three conditions. At least 3 messages must fail as well as 20%, so that one wrong number in a small class isn't an alert. After "token refused" nothing else is said that evening.
- 17 Dec 2026: checked with unit tests and on a local Postgres with the real worker. There each kind was raised once and its email tried three times against a local mail server, whose self-signed certificate our sender refused, as it should. **No real email has been sent yet:** that needs a mail provider. An app that is down can't alert. Left: 360 px screenshots and axe; the new translations are drafts for Monika.
