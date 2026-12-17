# P5 Today's message at home · status

What works today and what doesn't. No dated notes here: those go in the task's file ([`docs/tasks/`](../../tasks/README.md)).

Spec: [`spec.md`](spec.md)

## Built

- With today's message the link opens step by step: her voice and text → "Is everything OK?" (the reason, once) → concept → activity → `>,<,=` in sticks, scored by code → Done (T-90, T-91).
- On the picture question a tap only chooses; Submit sends it. Two submits whatever they are, then locked; nothing says right or wrong, and the answer never reaches the phone; code scores the latest (T-90, D-108).
- For an add or subtract lesson (`TodaysMessage:ArithmeticExercises`, on by default; `false` turns it off), the picture question is the sum, e.g. "248 + 438 = ?", with three stick pictures to choose from. The numeral shows only on the one tapped, the same two-submit rule applies, and code scores the number (D-116, T-128).
- Done asks **Was this helpful?** with Yes and No (T-182). It is optional, sent on the tap, and another tap changes it. The teacher and the team see only counts per lesson.
- **Recent lessons**, above the stop link on every page that still opens: this child's messages whose links still open (14 days), newest first, each opening its own page (T-183). Done or not done shows only where the message has a question, since opens are never counted (D-20). A catch-up she withdrew is left out; an expired or stopped link has no list.
- **We need help** (T-181): a link in the footer, and a button on Done, opens three fixed choices: We couldn't do it, We didn't understand the audio, Please call me. One choice per link; a later one replaces it, and without a network it waits. No free text, no voice.
- Once opened, the page and its clips work without a network until the link expires (T-179, D-138), with "No network. This page is saved on your phone." Answers made then wait ("Waiting to send") and go once, in order. Stopping messages and Recent lessons need a network.
- Every step has Back (but the first) and its title in one row, then the teacher line; a reopened link starts at the first step (T-116).
- A stop link is on every step; removed sections are skipped (T-91).
- Her note is shown in the family's home language, Kannada included, whatever language she wrote it in, and marked with that language so a screen reader reads it right (T-119, D-111).
- The players (greeting, lesson, steps) share one player (T-177): after a dropped download it keeps its place and goes on from there, by itself once the phone is online or on the next tap. A slider shows how far it has played and can be moved; once it has started there are **Back 10 s** and **From the start**.
- The activity step has a player for the steps, voiced after the AI disclosure; without a clip (too long to voice, or a draft made before) it is text only (T-120).
- When the lesson has a link on the admin page, the steps include "Watch how it's taught" with that video (T-94, D-106); the teacher can remove it.
- The concept is 5–6 sentences, about a minute heard with the AI notice: what the lesson is and how the book teaches it, one worked example step by step, and the idea to remember. A9 builds it on the lesson's stored description and worked examples (T-141, D-123).
- A lesson without the book's exercises (T-139, D-121) has no picture question: the steps go concept → activity → (video) → Done, and Done says "Thank you for doing it together" instead of that the teacher will see the answer. The WhatsApp template still says a picture question is ready (accepted for now).

## Known gaps and drafts

- No design card.
- Today's message inside the WhatsApp chat (T-106) is built behind `WhatsApp:ChatLesson:Enabled` and off: the same sections as voice notes, one text, reply buttons and a list; taps count as on this page.

## Open tasks

Task files that name this screen:

```bash
grep -l "^| Screens | .*P5-todays-message" docs/tasks/[TM]-*.md
```
