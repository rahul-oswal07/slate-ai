# T-206 · START in the chat to get messages again

| | |
|---|---|
| Status | Done (#410) |
| Issue | #384 |
| Owner | R |
| Screens | delivery |
| Source | Rahul, 27 Nov 2026 (delivery list); D-30 (stop and restart), FR-19; S |

## What

A family can reply STOP (or the word in their language) to stop messages, but getting them back needs the restart link (D-30). Accept **START**, or the word in each of our languages, alone, in any case. It clears the family's stop and replies with a confirmation in their language.

## Acceptance criteria

- Only a stop the family made is undone this way; consent No or No phone stays as the school set it.
- Each message handled once (per message ID).
- The words are in `ChatWording` beside STOP's, for en, kn, te, ta, hi.
- All new strings in en, kn, te, ta, hi.

## How it's tested

- Unit tests for the words; API tests with recorded webhook payloads.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. START, or the word in any of our languages, alone, undoes the family's own stop for every child the number is saved for, and confirms in their language. A child with consent No or No phone gets no confirmation, because no message would come. A chat STOP is now stored with the time the family sent it, so a START that arrives late can't undo a newer STOP. The reply to STOP says how to get the messages back.
- Left: works only where the chat webhook is on (`WhatsApp:ChatLesson:Enabled`, off everywhere today). The store's query is not covered by a Db test (ask first); it was tried on a local Postgres through the signed webhook (STOP, an older START refused, a newer START clears the stop). kn, te, ta and hi words are drafts for Monika.
