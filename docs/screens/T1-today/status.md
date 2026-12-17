# T1 Today · status

What works today and what doesn't. No dated notes here: those go in the task's file ([`docs/tasks/`](../../tasks/README.md)).

Spec: [`spec.md`](spec.md)

## Built

- **Holiday (T-163, D-134):** on a day of the school calendar (`/admin/calendar`) the attendance card says which holiday it is and its last day, and the steps, the next-step button, the recap reminder and the lesson card are hidden. "My class has school today" opens the register; once marked, the day is an ordinary one. Offline, the card comes from the saved copy of the day.
- **Attendance:** a simulated SATS register arrives at 9:00 (retry 2 pm). The teacher's marking wins over a late feed, and the register works offline through the Dexie outbox (T-12, D-69).
- There is a day strip (T-49).
- **Since yesterday** (T-164, D-53): under the next-step button, what families did since she last opened Today for this class, and at least since the previous school day began: families asking for help (T-181, always first, with the lesson and never a number), answers with their level, reasons for absence, stopped messages. Then the latest first, four rows and **See all**; each opens that child on Missed, in that week. No card when nothing happened. Today's own answers stay in the answers table. The window is kept per teacher and class and doesn't move when she reloads the same day.
- **One next step:** under the day strip, one primary button follows the day: Record today's lesson → Confirm today's lesson → Check today's message → See answers. Every other button on Today is secondary. Nothing shows when there is nothing to do now (T-96).
- Once the lesson is confirmed, the mic is outlined rather than the amber hero, unless she came back with Re-record (T-96).
- **Lesson:** recorded as a voice note, with an optional photo, or picked from the list; confirmed on [T2 Lesson confirm](../T2-lesson-confirm/status.md). "Add a photo of the page" and "Pick from the list" sit side by side as outlined tiles (part of T-96).
- **Tonight's message** is one card (T-86, D-126). It has a checklist (the evening message approved once · lesson and page · today's message, waiting with **Check and approve** or approved), so there is no separate Today's message card any more.
- Its status line says when the message goes and what holds it: the 6 pm send time, the wait for her approval of today's message (with the minutes left after 6 pm), "being written", or "going now". The times come from the API's `goesAt`, worked out by the 6 pm job's own rule (`EveningSchedule`).
- The card lists every absent child with their language, whether today's message goes with theirs, or why nothing goes. **Preview** opens that family's real text in their language.
- After the send the card is a receipt: "Sent at hh:mm · with today's message" or "· text only", and only the children left out.
- Once the lesson is confirmed, the record card stays until today's message is approved, or, on a day without one, until tonight's message has gone: the lesson shows as one line ("Today: … · p …") with Change above the mic, and a new note replaces the lesson (T-114, D-104). After that, only the confirmed lesson shows.
- Once tonight's message has gone to families (any evening message for the day, with or without today's message), the lesson can't change: Today shows the confirmed lesson with "Tonight's message about this lesson has gone to families, so it can't be changed", without Change or the mic, and the API refuses another lesson (409). A change refused that way goes back to the confirmed lesson on screen (T-143, D-124).
- The confirmed lesson shows a **Book exercises** tag under its page when the lesson has the book's exercises (T-128).
- After Re-record on Lesson confirm, Today shows the mic, idle, with focus on it (T-114).
- There is no lesson audio tick: today's message's concept clip is the lesson audio (T-114, D-105).
- After the send, Today shows "sent to N · M answered" and a child · answer · level table (T-92). The level comes from the latest of up to two submits: Got it, Needs help or Not answered yet; Today checks again until every answer is locked (D-108).
- Each level is an icon and a word in its own colour token, the same tag as on Missed, the child view, Back today and Week (T-97).
- **Class dropdown** above the date: "3A · Grade 3 · Kannada medium" for each class she belongs to, always shown, also with one class. Picking one switches every screen, the header and the bottom nav's badges, and is kept in this browser per teacher; a class she has left falls back to her default (the class she is main teacher of). A half-done correction or lesson pick is left behind on a switch; marks waiting offline still go to the class they were made in (T-115).
- In the demo class, arrows beside Today's date step a day back or forward, tapping the date opens the calendar, and Back to today sits below it. Today then loads and writes that day (T-134, D-120).

## Known gaps and drafts

- SATS is simulated.
- "Since yesterday" shows catch-ups that were answered, not ones only opened: opens aren't recorded (D-36).
- Its event lines, and all its te, ta and hi strings, are drafts for Monika; **See all** unfolds the list instead of opening Missed as her card says (T-164).
- The record card's one-line lesson strings in kn, te, ta and hi are drafts for Monika (T-114).
- The design card is not updated for T-108, T-109 or T-114, or for T-109 (the gear left the title row; Settings is in the header's profile menu) (Monika's file).
- The design card is not updated for T-96's next-step button or outlined mic (Monika's file).
- The next-step labels in kn, te, ta and hi are drafts for Monika (T-96).
- Tonight's message strings (checklist, status line, Preview) in kn, te, ta and hi are drafts for Monika (T-86).
- The design card is not updated for the one Tonight's message card (T-86) (Monika's file).
- Preview shows the family's text and says what goes with it; it doesn't replay today's message's pages (D-126).
- The design card has no class dropdown yet (T-115, Monika's file). The dropdown reuses the Profile screen's "Class" strings, so it adds no new copy.

## Open tasks

Task files that name this screen:

```bash
grep -l "^| Screens | .*T1-today" docs/tasks/[TM]-*.md
```
