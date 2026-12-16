# T-172 · Withdraw her voice consent from Settings

| | |
|---|---|
| Status | Built, not merged |
| Issue | #350 |
| Owner | R |
| Screens | T10-settings, T0-setup |
| Source | Rahul, 27 Nov 2026 (teacher screens list); D-44 (withdrawing deletes all greeting recordings, Settings → My greetings), D-70, T-133 (admin can already clear it); S |

## What

Only an admin can clear a teacher's voice consent (T-133). Add **My greeting** to Settings: play it, record it again, or **Withdraw consent**. Withdrawing asks first, then clears `ConsentAt` and deletes every greeting recording (D-44), using the same code as the admin's Clear. From then on families get messages without her voice, until she consents again.

## Acceptance criteria

- After withdrawing, no message, today's message or catch-up uses her recording, including ones approved before.
- She can consent and record again from the same place.
- Write endpoint takes `clientRequestId` and is idempotent.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- API tests: withdraw, then what's sent has no greeting; Vitest for the section.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. `POST /api/me/greeting/withdraw`; **Withdraw voice consent** under My greeting in Settings, with the design card's words and Keep focused. The admin's Clear and this share `VoiceConsent`. Withdrawing doesn't send her back to the Welcome, because the Welcome can't be passed without a greeting: new column `Teachers.VoiceConsentWithdrawnAt` (D-136). Today doesn't ask a teacher who withdrew to record.
- 17 Dec 2026: fixed on the way (test first): a catch-up keeps the greeting clip it was made with, and withdrawing **or recording again** deletes that clip, so a family's Play stopped at the missing first part and never reached the lesson. The deleted greeting is now left out, for the family and in her own preview. The demo snapshot export no longer copies a greeting into a file.
- Left: a voice note already delivered into a WhatsApp chat can't be taken back (the question says so). Greetings per language (D-52) don't exist yet. Not done: browser check, 360 px screenshots, axe. hi, ta and te are drafts for Monika, and so is the WhatsApp sentence in every language.
