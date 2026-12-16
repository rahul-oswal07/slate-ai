# AI pipeline · status

What works today and what doesn't. No dated notes here: those go in the task's file ([`docs/tasks/`](../../tasks/README.md)).

Spec: [`spec.md`](spec.md)

## Built

**AI** (all through `Ai/ILlmClient`, logged to `AiCalls`, no names sent):

| Prompt | Job | Latest eval |
|---|---|---|
| `a1-lesson-mapping` v3 | voice note / photo → competencies, with each lesson's page | 16/16 (13 Nov) |
| `a2-compression` v2 | choose 1–2 lessons from the code's candidate set, reasons in English and Kannada | 10/10 (1 Nov) |
| `a3-script` v4 | 90-second home-language script | 13/14 first pass, 14/14 after one retry (1 Nov); 14/14 first pass (25 Oct) |
| `a4-check` v3 | content check alongside 6 code checks, one retry | 11/11 incl. Hindi (25 Oct) |
| `a8-lesson-recap` v1 | evening lesson audio | 14/15 first pass, 15/15 after one retry (1 Nov) |
| `a9-todays-message` v5 | today's concept and activity for the book's compare exercises, from the lesson's description (T-141), the book and what she said in class (T-120); other languages from her Kannada; her note, in any language, written in every family language, Kannada included (T-119) | 28/28 first pass together with the sums prompt (16 Nov) |
| `a9-todays-message-sums` v2 | today's message for add and subtract lessons (D-116, T-128): adding and taking away with bundles; never writes a result; used only with `TodaysMessage:ArithmeticExercises` on (the default) | in the 28/28 above (16 Nov) |
| `a9-todays-message-lesson` v2 | today's message for a lesson without the book's exercises, no picture question (T-139, D-121) | 10/10 first pass (16 Nov) |
| `a10-textbook-outline` v1 | a textbook PDF → a draft curriculum (T-146, D-125): its chapters and printed pages | One eval for the three A10 prompts, both parts of the KTBS Grade 3 book (17 Nov): 60/60 lessons found, about 54/60 the same topic by name, 12/12 chapters; exercise accuracy not measured yet; about USD 5 a part |
| `a10-textbook-lessons` v1 | each chapter's lessons with typed exercises and pictures described; checked by code | as above |
| `a10-textbook-prerequisites` v1 | which lesson needs which; checked by code | as above |

Sarvam is used for STT (`saaras:v4`) and TTS (`bulbul:v3`, re-encoded to Opus 24 kbps, ~55 s / ~150 KB per catch-up). Numbers, candidate sets, buddies, scores and pacing are all computed in code.
- A brief error from Claude or Sarvam is tried again up to 3 times within 45 seconds (`Ai:Retry`), each try logged; what each step does when AI stays down is the table in `spec.md` (T-196).
- Each logged call keeps its tokens, prompt-cache writes included, also when the answer was cut off at its limit. `Ai:Prices` in `appsettings.json` holds each Claude model's price (from Anthropic's price list, 16 Dec 2026), and `/admin/ai-calls` shows the estimated cost; a new model in `Ai:Models` needs a price there, which a test checks (T-157).
- A verdict longer than the AI log's column (100) is stored cut to fit, so logging can never fail a catch-up or any other AI step (T-137).
- A catch-up script the teacher edited is only voiced (Sarvam TTS and the audio check): no A3 or A4 call; her words get the code checks instead (T-103, D-129).
- Each time a teacher confirms a lesson over A1's match, what A1 matched and what she chose are saved as an A1 eval case (`LessonFeedback`), with the outcome accepted, edited or replaced worked out in code (T-102).
- A **Change** after confirming a matched note corrects that note's case, so there is one case per note. `scripts/merge-lesson-feedback.mjs` merges the cases where A1 was wrong into the A1 eval file (T-190, `evals/README.md`).
- A saved case keeps curriculum IDs, A1's confidence and prompt version, and A1's own name-scrubbed summary and examples; never a name, transcript or audio (T-102).
- `GET /api/admin/lesson-feedback` lists the cases in the shape of `evals/cases/a1-lesson-mapping.json`, with A1's Kannada summary standing in for the transcript (T-102); `/admin/lesson-feedback` shows them and downloads the ones the eval can run (T-158).

## Known gaps and drafts

- The eval sets are smaller than the 25 cases per call that `quality.md` asks for.
- Teachers' saved corrections reach `evals/cases/a1-lesson-mapping.json` only when someone runs the merge script; none have been merged yet (T-190).

## Open tasks

Task files that name this area:

```bash
grep -l "^| Screens | .*ai-pipeline" docs/tasks/[TM]-*.md
```
