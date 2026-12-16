# T-207 · A reply when a family types in the chat

| | |
|---|---|
| Status | Built, not merged |
| Issue | #385 |
| Owner | R |
| Screens | delivery |
| Source | Rahul, 27 Nov 2026 (delivery list); works with T-181; new copy (Monika); S |

## What

A family who types a question in the chat gets no answer. Reply once with a fixed text in their language: this number doesn't read messages; tap **We need help** (T-181) on today's page, or talk to the teacher at school. The reply is inside the 24-hour window, so it's free.

## Acceptance criteria

- No AI reads or answers the family's text; the text isn't stored.
- At most one such reply per family per day.
- STOP and START (T-206) still work and get their own replies.
- All new strings in en, kn, te, ta, hi; tell Monika.

## How it's tested

- API tests with recorded webhook payloads: first text replied, second the same day not.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. The reply is `notRead` in `data/seed/whatsapp-chat.json` (version 3): this number can't read or answer messages, talk to the teacher at school, send STOP to stop. A voice note or a photo gets it too, since many families record rather than type. A reaction doesn't.
- 17 Dec 2026: "once per family per day" is kept in `ProcessedRequests` under an ID made from a child's ID and the day, not from the number. Two parents, or siblings on one number, count as one family. A family that stopped or hasn't consented gets nothing.
- 17 Dec 2026: the reply doesn't mention **We need help**, because T-181 isn't built. Add it to `notRead` there. The reply isn't always free: since 1 Oct 2026 Meta gives 1,000 free replies a month per number, then charges.
- 17 Dec 2026: works where the webhook is connected, which is nowhere yet (T-200). **Monika:** all five languages are new copy. Left: a try on a phone.
