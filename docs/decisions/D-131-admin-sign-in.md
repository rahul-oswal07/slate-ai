# D-131 · Admin pages open only to a signed-in admin

| | |
|---|---|
| Status | Accepted |
| Owner | Rahul, 8 Dec 2026 |
| Gate | T-148 |
| Screens | admin, T9-sign-in, delivery |

## Decision

Every admin page and every route under `/api/admin` was open to anyone with the address (D-112). Anyone could read children's names, change the WhatsApp numbers families are sent to, change a child's home language, clear a teacher's voice consent, upload a textbook and send a WhatsApp test. That was fine for judging, but not for real families, and the admin tasks after the finale (T-149 to T-163) add more of the same. T-148 asked for a choice: one key per server, or an admin role on a teacher login.

## Recommendation

- **An admin is a teacher whose phone is listed in `Admin:Phones`.** She signs in on the usual `/login` with phone and PIN (D-40), with the same session cookie, 5-try lockout and sign-out. On a server the list is set from the environment only: `Admin__Phones__0`, `Admin__Phones__1`, …. Numbers are compared after `PhoneNumber.Normalise`, so `+91 90000 00000` and `9000000000` match. There is no migration and no column.
- **Checked on every request** (`IAdminAccess`), not stored in the cookie. A phone removed from the list loses access at the next restart.
- **No list means no admins:** the pages are closed by default.
- **The demo's one-tap sign-in (`POST /api/demo/login`) is never an admin**, whatever its phone. Only a PIN sign-in puts the `pin_session` claim in the session, and the check needs it. A session from before D-131 doesn't have it either (it could have come from the demo, and sessions last 30 days), so an admin signs in once more after the deploy.
- **Every route under `/api/admin`** is guarded by path (`AdminGuard`), so a route added later is covered without opting in:
  - no session → **401**;
  - a signed-in teacher who isn't an admin → **404**, so she can't tell the routes exist (as D-83 did).

  This includes the WhatsApp test send, `lesson-feedback` and the curriculum imports.
- **`GET /api/me` (and sign-in, welcome, greeting save) carry `isAdmin`.** The web uses it to show one of three things on `/admin*`:
  - signed out: a Sign in button that goes to `/login?next=<page>`, and returns there afterwards (only `/admin…` paths are accepted as `next`);
  - signed in but not an admin: "This account can't open the admin pages" and Log out;
  - an admin: the page, with Log out in its nav.
- **Locally**, `appsettings.Development.json` lists the demo class teacher's phone `9000000000`, so a local run opens the admin pages after signing in as Shobha with her PIN. Staging and prod run as Production and never load that file, so the demo teachers aren't admins there unless the server's own setting lists them.
- Unchanged:
  - admin responses still carry `Cache-Control: no-store` and `X-Robots-Tag: noindex`;
  - the pages are still linked from nowhere in the app;
  - `/demo`, `/demo/ai` and `/demo/family/*` don't change;
  - no admin route sends a lesson message to a parent (guardrail 3).

Supersedes D-112.

## Notes

- 8 Dec 2026: Rahul chose the admin role on a teacher login (from `Admin__Phones`) over a key per server and over an `IsAdmin` column. Built in T-148. **Before this reaches a server, set `Admin__Phones__0` there**, or nobody can open its admin pages.
- 16 Dec 2026: only a PIN sign-in counts (`pin_session`). The demo logins' phones and PIN are public in this repo, so change a teacher's PIN on the server before listing her phone there.
