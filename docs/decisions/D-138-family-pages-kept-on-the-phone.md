# D-138 · An opened family page stays on the phone until its link expires

| | |
|---|---|
| Status | Accepted |
| Owner | Rahul (left to Claude, 17 Dec 2026) |
| Gate | T-179 |
| Screens | P0-evening-message, P1-P4-catch-up, P5-todays-message, P6-weekly-star, app-shell |

## Decision

D-70 kept offline use to attendance and voice notes. T-179 asks for family pages that work without data once opened, so it had to be settled what a family's phone may keep, and for how long.

## Recommendation

- The phone keeps what the page already shows: the page as the API sent it, and its clips. Nothing about another child or another message.
- It is kept in the browser's own storage (IndexedDB), per link. The API says when the link expires, and the phone opens nothing kept after that.
- It is removed when the link expires, when the API answers 404 or 410, and when the family stops messages. A phone can only do this when the app is opened on it.
- The clips are downloaded when the page opens, also if nobody plays them. That costs the family up to about 300 KB a message, and is the price of playing it later without data.
- Answers made without a network wait on the phone and go in order with the same `clientRequestId`. The server still decides (two submits, expiry, stop); one it refuses is dropped.
- Stopping messages is never queued. It fails with a message, because "Messages stopped" must be true when it is shown.

## Notes

- 17 Dec 2026: built in T-179.
