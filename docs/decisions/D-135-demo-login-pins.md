# D-135 · Only an admin changes the PIN of a demo login

| | |
|---|---|
| Status | Accepted |
| Owner | Rahul (left to Claude, 17 Dec 2026) |
| Gate | T-174 |
| Screens | T11-profile, T9-sign-in |

## Decision

Teachers can change their own PIN on Profile (T-174). The demo logins are shared: their phone numbers and PIN are public, so that anyone can try the app. One visitor who changes the PIN would shut everyone else out.

## Recommendation

- A teacher who belongs to the seeded demo class can't change the PIN herself: the API answers 409 `{ reason: "demo" }`, and Profile says an admin does it. An admin still can, on `/admin/teachers` (T-149).
- It follows the class, not the demo switch (`Demo:Enabled`), because the logins stay public when the demo pages are off.
- A teacher in the demo class and in a real one (Monika) is a demo login too.

## Notes

- 17 Dec 2026: built in T-174.
