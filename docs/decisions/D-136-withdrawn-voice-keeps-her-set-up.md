# D-136 · A teacher who withdraws her voice consent stays set up

| | |
|---|---|
| Status | Accepted |
| Owner | Rahul (left to Claude, 17 Dec 2026) |
| Gate | T-172 |
| Screens | T10-settings, T0-setup, T1-today |

## Decision

`Teachers.ConsentAt` is both her voice consent and the first-run gate: null opens the Welcome (D-40). The design card says withdrawing clears it. She would then be sent to the Welcome at once, where she can only go on by recording a greeting, or with the microphone blocked. Withdrawing her voice would shut her out of the app until she consented again.

## Recommendation

- Withdrawing clears `ConsentAt` and sets `VoiceConsentWithdrawnAt`. Either one counts as set up, so she keeps working and messages go without her voice.
- Today doesn't offer "Record your greeting" to her. Settings does, with the consent tick.
- Recording again sets `ConsentAt` to the new date and clears `VoiceConsentWithdrawnAt`.
- An admin's Clear consent (T-133) is unchanged: it clears both, and her next visit opens the Welcome.

## Notes

- 17 Dec 2026: built in T-172.
