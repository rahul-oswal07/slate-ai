# T-196 · Retries for brief AI errors, and an outage drill

| | |
|---|---|
| Status | Built, not merged |
| Issue | #374 |
| Owner | R |
| Screens | ai-pipeline, T1-today, T3-approve |
| Source | Rahul, 27 Nov 2026 (AI list); `ClaudeLlmClient` has no retry; guardrail 2 (fall back to rules); S–M |

## What

A brief error from Claude or Sarvam (rate limit, overloaded, timeout) fails the step straight away. Add a retry with backoff and a time limit for those errors only, in `ILlmClient` and the speech client. Every attempt is logged.

Then a drill, as tests: with Claude down and with Sarvam down, what each step does (A1, A2, A3, A4, A8, A9, A10, STT, TTS) and what the teacher sees. The rules fallback where there is one; nothing sent that she didn't approve; a clear message where there's no fallback.

## Acceptance criteria

- Refusals and invalid output are never retried as brief errors.
- Total wait per step stays under a limit from config.
- A table of what each step does when AI is down goes in `docs/areas/ai-pipeline/spec.md`.

## How it's tested

- Unit tests with a fake client that fails N times; one test per step with AI down.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. `BriefRetry` goes around the logged Claude, speech-to-text and voice clients, so each try is its own AI log row: 4 tries, after 1, 3 and 9 seconds, none starting later than 45 seconds after the first (`Ai:Retry`). Claude's SDK was already retrying on its own, unlogged and without our limit; that is now off.
- 17 Dec 2026: the limit is on when a try may start. A single call can still take its own timeout (Claude's SDK 10 minutes, speech-to-text 30 seconds, voice 60), so a Claude or voice call that times out is not repeated, and a voice note that times out is sent once more.
- 17 Dec 2026: the drill found three places that kept asking an AI that was down, now fixed: A3, A8 and A9 went round a second time; a catch-up whose check (A4) couldn't run had its words written again; and A2 asked about each child in turn while the teacher waited. The table is in `docs/areas/ai-pipeline/spec.md`, one test per step.
- Left: not tried against a real outage, and no evals run (no prompt changed). The voice-note message says "could not hear the note clearly" also when Claude was down; a wording for that would be Monika's.
