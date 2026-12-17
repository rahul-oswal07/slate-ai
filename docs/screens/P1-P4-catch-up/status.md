# P1–P4 Catch-up at home · status

What works today and what doesn't. No dated notes here: those go in the task's file ([`docs/tasks/`](../../tasks/README.md)).

Spec: [`spec.md`](spec.md)

## Built

- The catch-up flow is Listen → activity with sticks → 3-picture check scored by code → Done. A stop link is on every page (T-15).
- The catch-up page's title in Kannada is "{child} ಅವರ ಪಾಠ", with no suffix glued to the name (T-101).
- Done tells the family the child earned a star for doing the catch-up (T-63). It is a picture only: nothing counts it (D-118, T-125).
- The answer: choose, then "This one, send"; their choice comes back with Try again and Next; after the second send it is locked. The latest counts on the teacher's ledger; nothing says right or wrong (D-108).
- Done asks **Was this helpful?** with Yes and No (T-182). It is optional, sent on the tap, and another tap changes it. The teacher and the team see only counts per lesson.
- **Recent lessons**, above the stop link on every page that still opens: this child's messages whose links still open (14 days), newest first, each opening its own page (T-183). Done or not done shows only where the message has a question, since opens are never counted (D-20). A catch-up she withdrew is left out; an expired or stopped link has no list.
- **We need help** (T-181): a link in the footer, and a button on Done, opens three fixed choices: We couldn't do it, We didn't understand the audio, Please call me. One choice per link; a later one replaces it, and without a network it waits. No free text, no voice.
- Once opened, the page and its clips work without a network until the link expires (T-179, D-138), with "No network. This page is saved on your phone." Answers made then wait ("Waiting to send") and go once, in order. Stopping messages and Recent lessons need a network.
- Every step has Back (but Listen) and its title in one row, then the teacher line; a reopened link starts at Listen; Back from Done opens the answer page (T-116).
- The players (greeting, lesson, steps) share one player (T-177): after a dropped download it keeps its place and goes on from there, by itself once the phone is online or on the next tap. A slider shows how far it has played and can be moved; once it has started there are **Back 10 s** and **From the start**.
- Listen shows the teacher's note under the teacher line when she wrote one, as she typed it (T-103).
- The activity page links the lesson's video when it has one, before Next (T-103).
- The question shows the sum once, as code wrote it. Only place value and biggest/smallest questions also show A3's sentence, which she sees on Approve too (T-187).
- When her greeting is gone (she withdrew her consent or recorded another one), Listen starts with the computer voice and the lesson (T-172).
- The page carries only what she approved at its version; a section she removed (video, note) is not shown (T-103).

## Known gaps and drafts

- A3 still writes a sentence for every picture question; for sums it is not shown (T-187).

## Open tasks

Task files that name this screen:

```bash
grep -l "^| Screens | .*P1-P4-catch-up" docs/tasks/[TM]-*.md
```
