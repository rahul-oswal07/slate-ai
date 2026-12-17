# T-181 · "We need help": a family can tell the teacher

| | |
|---|---|
| Status | Built, not merged |
| Issue | #359 |
| Owner | R |
| Screens | P1-P4-catch-up, P5-todays-message, P0-evening-message, T1-today |
| Source | Rahul, 27 Nov 2026 (parent screens list); D-63 (picture choices, no voice); works with T-164; new copy on Monika's cards; M |

## What

A family that couldn't do the lesson has no way to say so. Add **We need help** on Done and in the footer of every family page. It has fixed choices only:

- We couldn't do it;
- We didn't understand the audio;
- Please call me.

No free text and no voice, so nothing needs reading for safety and nothing goes to AI. The teacher sees it on Today (in "Since yesterday", T-164), with the child and the lesson.

## Acceptance criteria

- One tap per choice per link; a later tap replaces it; a replayed `clientRequestId` changes nothing.
- "Please call me" shows the teacher who, not the number; she calls as she would today.
- Refused on a stopped or expired link (409 / 410).
- Nothing here reaches the ledger's levels.
- All new strings in en, kn, te, ta, hi; tell Monika.

## How it's tested

- API tests for the rules above; Vitest for the choices and for how it shows on Today.
- `docs/database.md` updated with the migration.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: when this is built, also add it to the chat's fixed reply (`notRead` in `data/seed/whatsapp-chat.json`, T-207).
- 17 Dec 2026: built. `POST /api/p/{token}/help` stores one choice per link on the message itself. Today lists these families first, and the child's history keeps the line after Today's window has passed.
- 17 Dec 2026: the weekly star page has no **We need help**: it isn't in this task's screens, and two of the three choices are about a lesson.
- 17 Dec 2026: there is no "I have called them" for the teacher; the line leaves Today by itself with the window (T-164).
- 17 Dec 2026: the chat's fixed reply now points to it (`notRead`, version 4). When today's message goes inside the chat (T-106, off) the family may have no link to open.
- 17 Dec 2026: tried in Chromium at 360 px against a local server: a tap on the evening page, then Today and the child's history. Left: axe, a phone. **Monika:** all strings in the five languages, and the changed chat reply, are new copy.
