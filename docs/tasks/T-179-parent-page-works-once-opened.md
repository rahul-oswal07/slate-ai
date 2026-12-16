# T-179 · A family page works without data once opened

| | |
|---|---|
| Status | Built, not merged |
| Issue | #357 |
| Owner | R |
| Screens | P0-evening-message, P1-P4-catch-up, P5-todays-message, app-shell |
| Source | Rahul, 27 Nov 2026 (parent screens list); D-70 (offline beyond attendance and voice notes); M |

## What

Families often open the link when they get it and do it with the child later, when there may be no data. Once a family page has opened, keep it and its audio on the phone so it opens and plays offline until the link expires (14 days).

Taps made offline (reason, answer) wait on the phone and send when back online, with a "Waiting to send" line.

## Acceptance criteria

- After one open, the page and every clip on it work in airplane mode.
- Answers made offline are sent once (`clientRequestId`); the two-submit rule (D-108) still holds on the server.
- Nothing is kept after the link expires or the family stops messages.
- The kept data holds only what the page already shows.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- Vitest for the outbox and the waiting state; API test for replayed answers.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built (D-138). `features/parent/kept.ts` keeps the page, its clips and waiting answers in three IndexedDB tables. Evening and star pages now say when they expire (`expiresAt`), as catch-ups did.
- 17 Dec 2026: her greeting's address now names the recording (`?v=`), so a phone that kept the old one gets the new one. Before, a browser could also play the old one for a day.
- 17 Dec 2026: a phone that can't store anything (full, or a private window) works as before: online only, with "Could not send" and Try again.
- 17 Dec 2026: checked in Chromium against a local server: a plain evening page opened in a new tab with the network off, and a reason given there went once when it came back. The clip offline is proven only by the unit test, since that message had none.
- 17 Dec 2026: "nothing is kept after expiry" holds when the app is next opened on that phone; a web page can't clean up while closed.
- 17 Dec 2026: left: Android Chrome and iPhone in airplane mode with a clip (iPhones may clear a site's storage after 7 days without a visit), 360 px screenshots and axe; the kn, te, ta and hi strings are drafts for Monika.
