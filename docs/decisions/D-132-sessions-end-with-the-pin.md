# D-132 · A PIN reset ends a teacher's open sessions

| | |
|---|---|
| Status | Accepted |
| Owner | Rahul (left to Claude, 16 Dec 2026) |
| Gate | T-149 |
| Screens | admin, T9-sign-in |

## Decision

Sessions last 30 days and renew with use (D-40). If resetting a PIN left them open, someone who had signed in with a leaked PIN would stay in, and the demo logins' PIN is public in this repo.

## Recommendation

- `Teachers.SessionVersion` (int, 0 to start). The session carries the version it was signed in with, and every request with a session compares the two. A different version, or a teacher who no longer exists, ends the session.
- Resetting a PIN raises it, so she is signed out on every phone. Writes waiting in her offline outbox stay there and go after she signs in again.
- An admin who resets her own PIN stays signed in on that browser only.
- A session from before this change reads as version 0, so nobody is signed out by the deploy.
- Cost: one read of `Teachers` by key on each request with a session.

## Notes

- 16 Dec 2026: built in T-149.
