# T-148 · Admin sign-in for the admin pages

| | |
|---|---|
| Status | Built, not merged |
| Issue | #326 |
| Owner | R |
| Screens | admin |
| Source | Rahul, 27 Nov 2026 (admin pages list); D-131 (supersedes D-112); M |

## What

Every admin page, and the admin API behind it, opens without a key (D-112). Anyone with the address can read children's names, change the WhatsApp numbers families are sent to, change a child's home language, clear a teacher's voice consent, upload a textbook and send a WhatsApp test. That was fine for judging; it isn't for real families.

Add an admin sign-in. Options for the decision:

- **A key per server** (like D-83's `Admin:Key`, from the environment): typed once on `/admin`, kept for the session, sent as a header.
- **An admin role on a teacher login**: sign in with phone and PIN as usual, and the admin pages open only for a teacher marked admin.

Write the decision (next free D- number, superseding D-112) before building.

## Acceptance criteria

- Without the admin sign-in, every `/api/admin/*` endpoint (including the WhatsApp test send and `lesson-feedback`) and the curriculum import endpoints refuse (401 or 404, as decided); the pages show a sign-in, not data.
- The sign-in survives a restart and a deploy; signing out works.
- The secret comes only from environment or user-secrets; nothing in the repo.
- The demo (`/demo`, `/demo/ai`, `/demo/family/*`) works as it does today.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- API tests over `FakeApi` for every admin endpoint: refused without sign-in, allowed with it.
- Vitest for the sign-in on `/admin`; the existing e2e specs keep passing.

## Notes

- 16 Dec 2026: the admin check now needs a session from a PIN sign-in (`pin_session` claim) instead of refusing ones marked as the demo's: a demo session from before the deploy had no mark and would have passed for 30 days or more. Test `A_session_from_before_D131_is_never_an_admin`. **Before listing a phone on a server, change that teacher's PIN there** (clear the stored `PinHash`, see `docs/status.md`): the demo logins' phones and PIN are in this public repo, so listing one as it is would leave the admin pages open to anyone who reads it.
- 8 Dec 2026: built (D-131, Rahul chose an admin role on a teacher login over a key per server). API: `AdminAccess` (her phone in `Admin:Phones`, checked per request; a demo-login session never counts) and `AdminGuard` on every `/api/admin` path (401 signed out, 404 not an admin); `isAdmin` on `/api/me`, sign-in, welcome and greeting save; `IAuthStore.GetPhoneAsync`. Web: `AdminGate` on every admin route (Sign in → `/login?next=…` and back, or "can't open" + Log out), Log out in the admin nav; strings in en, kn, te, ta, hi (non-English drafts). Tests: `AdminGuardTests` walks every mapped admin route (30), the existing admin endpoint tests use `CreateAdminClient()`, the T-140 Db test lists the demo teacher in `Admin:Phones`; Vitest `AdminGate.test.tsx` and two `LoginScreen` cases. Left: set `Admin__Phones__0` on staging before merging (merges deploy there) and on prod before the next tag.
- 27 Nov 2026: proposed from the list of missing admin pages. Needed before T-149, T-151 and T-152 go to a server.
