# P0 Evening message and reason · status

What works today and what doesn't. No dated notes here: those go in the task's file ([`docs/tasks/`](../../tasks/README.md)).

Spec: [`spec.md`](spec.md)

## Built

- **Families** (`/p/<token>`, no sign-in): the evening message with a reason in 5 pictures (T-44, T-45).
- The evening wording is v4 (D-99): code names the book inside the page slot, and Kannada says "{child} ಅವರ ಜಾಗ" (T-101).
- The players (greeting, lesson, steps) share one player (T-177): after a dropped download it keeps its place and goes on from there, by itself once the phone is online or on the next tap. A slider shows how far it has played and can be moved; once it has started there are **Back 10 s** and **From the start**.
- **Recent lessons**, above the stop link on every page that still opens: this child's messages whose links still open (14 days), newest first, each opening its own page (T-183). Done or not done shows only where the message has a question, since opens are never counted (D-20). A catch-up she withdrew is left out; an expired or stopped link has no list.
- **We need help** (T-181): a link in the footer opens three fixed choices: We couldn't do it, We didn't understand the audio, Please call me. One choice per link; a later one replaces it, and without a network it waits. No free text, no voice.
- Once opened, the page and its clips work without a network until the link expires (T-179, D-138), with "No network. This page is saved on your phone." Answers made then wait ("Waiting to send") and go once, in order. Stopping messages and Recent lessons need a network.
- An approved lesson clip plays with the message, behind the spoken AI disclosure (T-62).
- The plain message has the title row ("Today's message", no Back) and the teacher line; its reason page has Back to the message (T-116).

## Known gaps and drafts

- The Telugu and Tamil evening text attach a suffix to a name written in Latin letters (`{child}ని`, `{child}இன்`); native review (T-26) asked for no change.
- She has to approve the v4 wording once on each server before any evening or today's message goes (see [`../../status.md`](../../status.md), Next).

## Open tasks

Task files that name this screen:

```bash
grep -l "^| Screens | .*P0-evening-message" docs/tasks/[TM]-*.md
```
