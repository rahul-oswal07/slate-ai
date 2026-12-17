# Admin pages · status

What works today and what doesn't. No dated notes here: those go in the task's file ([`docs/tasks/`](../../tasks/README.md)).

Spec: [`spec.md`](spec.md)

## Built

- Admin pages for greetings and lesson audio (T-66–T-68).
- **`/admin`** lists every admin page with its address and what it is for, and every page's nav links back to it (T-94). It asks the API nothing.
- `/admin` and every admin page's nav also link to the demo's Under the hood on its own, `/demo/ai`, with what it is for (T-142).
- **Lesson links** (`/admin/lesson-links`): every chapter and lesson with one video link each (any https link), saved per lesson for every class that follows the curriculum (T-94, D-106).
- Once a textbook curriculum is published, **Curriculum** at the top of the lesson links page chooses whose lessons it shows: links and descriptions are kept per curriculum, the last choice is remembered in the browser, and it can't change while typed links are unsaved (T-160). Its kn, te, ta and hi strings are drafts for Monika.
- The lesson-links search has a placeholder: "Lesson name or ID, e.g. compare" (T-96).
- The lesson links page starts with every chapter folded and "N of M linked" on each; a search (English or Kannada name, or ID) and "Only lessons without a link" narrow it; links typed in any rows are saved together from a bar at the bottom, a refused link stays as typed with how to fix it, and leaving with unsaved links asks first (T-94).
- The kn, te, ta and hi strings of the lesson links page are drafts for Monika (T-94).
- Under each lesson, **About this lesson** shows its description and worked examples (what today's message's spoken concept is built on) with where they came from: From the textbook, Written for this app or Edited here. Edit / Save / Cancel per lesson; refused text stays with how to fix it; each chapter also says "N described" (T-141, D-123).
- Every server loads the descriptions from `data/lesson-content/grade3-maths.json` at startup (61 lessons, 60 from the textbook); an edit made here is never overwritten (T-141).
- The kn, te, ta and hi strings of About this lesson are drafts for Monika (T-141).
- `scripts/set-lesson-links.mjs` sets a DIKSHA link on every lesson that has one in `data/lesson-links/diksha-kn.json` (54 of 61). It is a dry run unless `--apply`, and keeps hand-set links unless `--overwrite` (T-138). It signs in as an admin with `SLATE_ADMIN_PHONE` and `SLATE_ADMIN_PIN`, and `--curriculum <id>` sets a published curriculum's links (T-160).
- **Children** (`/admin/children`): every class's children by roll number with the numbers saved for their family, the only ones WhatsApp uses (T-123, D-114), and a note when consent or "stop" means nothing is sent; Edit / Save / Cancel and Clear per number (T-118, D-110).
- Each family has an optional Number 1 and Number 2, saved and cleared separately; every WhatsApp message goes to each one saved. "No number" shows only when both are empty (T-140, D-122).
- A number saved there is stored as E.164 (a 10-digit Indian mobile gets +91), is the only kind WhatsApp dials, and survives the demo Reset (both numbers); seeded numbers are never shown (T-118, T-140).
- Each child's home language can be changed there too, from a picker of Kannada, English, Telugu, Tamil and Hindi that saves on change. A changed language shows "Changed here", is used for everything made or sent after it, and survives the demo Reset. What was already made keeps its language (T-122, D-113).
- In the demo class, each child on the children page links to their simulated family phone, `/demo/family/<id>`. Other classes have no link, and with the demo off neither does the demo class (T-130).
- **Add child**, **Edit child** (name, roll number, class) and **Remove** on the children page. A roll number is unique in a class. Another class moves the child at once; registers, lessons and messages from before stay with the old class. Remove asks first and then deletes everything about the child (FR-15). A new child starts without consent, so nothing is sent yet (T-152).
- **Import a class list** per class from a CSV (roll number, first name, home language as a code or name, Number 1, Number 2; header optional, at most 200 rows): every row is shown with its problems before anything is saved, and a row with a problem is left out only by choice (T-152).
- **Consent** per child (Yes, No, No phone, from the paper form) on the children page, saved at once with when and who, and kept across the demo Reset. With No or No phone nothing is sent, including what was already queued; a family's own stop stays whatever is marked (T-153, D-133).
- The demo Reset puts the demo class back to the seed's children, including one who was moved; children added to it are removed (T-152).
- The kn, te, ta and hi strings of the children page are drafts for Monika (T-118, T-122, T-130, T-152, T-153).
- **Classes** (`/admin/classes`): every class with its grade, medium, curriculum, number of children and teachers. New class; edit the name, medium, teachers and main teacher (the one families see named); the grade is chosen once. Names are unique within a grade and medium. Only a class with no children and nothing recorded can be deleted (T-150).
- A teacher taken off a class can't open it from her next request, and one added can, without signing in again (T-150).
- The kn, te, ta and hi strings of the classes page are drafts for Monika (T-150).
- **Teachers** (`/admin/teachers`): each teacher's class, voice consent and greeting length. Clear consent asks first, then clears `Teacher.ConsentAt` and deletes her greeting (D-44): at her next visit she sees the Welcome and records it again (T-133). A teacher who withdrew it herself in Settings is shown as that, with the date (T-172).
- **Reset PIN** on each teacher: the new PIN (4 to 6 digits) typed twice. The old one stops working, a lockout is lifted and she is signed out on every phone; an admin who resets her own stays signed in on that browser (T-149, D-132).
- **Add teacher** (name, phone, first PIN, classes), **Edit** (name, phone) and **Switch off / on** on the teachers page. One switched off can't sign in and her sessions end; what she approved and recorded stays. The main teacher of a class can't be switched off until the class has another one, and an admin can't lock herself out (T-151).
- The kn, te, ta and hi strings of the teachers page are drafts for Monika (T-133, T-149, T-151).
- The kn, te, ta and hi strings of the Under the hood entry are drafts for Monika (T-142).
- **Approvals** (`/admin/approvals`): per class, whether the evening message (each language), the weekly star wording and today's message are approved, how many of the week's catch-ups wait, and in a line what the teacher still has to do. An approval of an older version shows as needing approval again. Read only: nothing can be approved, edited or sent there (T-155). Its kn, te, ta and hi strings are drafts for Monika.
- **Delivery log** (`/admin/deliveries`): the messages queued for families on a day, for one class or all, one row per family number: kind, masked number, delivered with its time (when Meta's webhook is connected, T-200) / sent / waiting / skipped / failed with the reason, tries and times, and counts at the top. Once a message has gone by WhatsApp that month, the day's and the month's estimated cost (T-202). **Retry** on a failed one sends the same message again, with consent, stop and expiry checked again. Below it, a WhatsApp test message (Meta's `hello_world`) to a family with a saved number (T-154).
- **WhatsApp setup on this server**, at the bottom of the delivery log: demo mode or WhatsApp, which secrets are set (never their values) and what each missing one stops, whether today's lesson goes into the chat, when a family's tap or reply last came in, and the languages each message is sent in (T-156). Beside each language, Meta's word on the template (approved, in review, rejected, paused, switched off, or not there), asked at most every 5 minutes. It flags a language the app sends that isn't approved, and one approved that the app doesn't send. Without the business account ID, or when Meta refuses or can't be reached, it says so (T-205).
- The kn, te, ta and hi strings of the delivery log are drafts for Monika (T-154, T-156).
- **School calendar** (`/admin/calendar`): holidays and breaks for every class, one day or a range of at most 120 days, with a name teachers read on Today. Coming ones and past ones are listed apart; each says how many classes already have attendance on its days (it stays, D-134). Two can't share a day. Removing one asks first; there is no editing, only removing and adding again.
- **Jobs** (`/admin/jobs`): the evening messages, approved catch-ups, weekly star and delivery to phones, each with its last run, what the last run that had something to do did (sent, classes waiting, skipped, failed) and its next run. Per class, tonight: sent, when it goes, what holds it (today's message or the lesson audio being written, or waiting for the teacher's approval) and until when, or why nothing goes. **Run now** is the worker's own run of that job, so the send time, approvals, holds and consent all apply; before the send time it is disabled. A warning shows when the jobs are off on the server or haven't run for five minutes. At the top, the last week's alerts to the team about evenings whose sends failed, and whether each was emailed (T-201). The textbook import has no Run now here: its progress and Try again are on the curriculum page.
- **AI calls** (`/admin/ai-calls`): every call to Claude and Sarvam over some days (the last 7 unless chosen, 92 at most), filtered by class, what for and result, with totals overall, per day and per purpose (calls, failed, output not used, cost) and the newest 200 calls. No prompt text, transcript or name. The cost is an estimate from the prices in `Ai:Prices`; Sarvam has none there, so its calls show "no price" and are left out of the sum. A class shows only the calls about its children: lesson mapping, lesson audio and curriculum calls belong to no class (T-157). Its kn, te, ta and hi strings are drafts for Monika.
- **Lesson feedback** (`/admin/lesson-feedback`): from a chosen day on, each lesson confirmed after a voice note (the newest 500): day, class, what A1 matched and how sure, what the teacher confirmed when it differs, and how many she changed. **Download** saves them as the A1 eval's case file, without the ones it can't run: no summary, or a lesson that isn't in the built-in curriculum (T-158). Its kn, te, ta and hi strings are drafts for Monika.
- **Was it helpful?** (`/admin/helpful`): how many families said yes and no to each lesson's message over every class, the most No first, for the last 30 days or from a chosen day (T-182). No class, child or family is shown. Its kn, te, ta and hi strings are drafts for Monika.
- **Prompts and models** (`/admin/prompts`): each prompt file with its version, what it is for and the model it uses here, the Sarvam models and voice, and when each was last used on this server and how that went. It says when a key is missing, or AI is faked, and what that stops. Read only: no prompt text and no key is shown (T-159). Its kn, te, ta and hi strings are drafts for Monika.
- **Demo** (`/admin/demo`): one switch per server, off until switched on, that lets the demo teacher act as a past school day (T-134, D-120). It saves on change, shows when it last changed, and is disabled when the demo is off on this server. Its kn, te, ta and hi strings are drafts for Monika.
- **Curriculum** (`/admin/curriculum`, T-146, T-147, D-125):
  - Upload a textbook PDF (≤ 100 MB, ≤ 600 pages) with its name, grade, subject, medium, book and part. Claude (A10) reads it in the background into a draft curriculum.
  - Each import shows its progress ("Reading: step 7 of 25"), Try again when it stopped (it carries on where it stopped), and Discard, which asks first.
  - A ready import links to its draft.
  - Lists the built-in curriculum and every stored one, as draft or published.
  - Each class has a picker of the built-in curriculum and the published ones. A move that would lose lessons the class has taught is refused with their IDs.
- **A curriculum** (`/admin/curriculum/:id`, T-147):
  - Shows the import's notes about the book, then chapters → lessons, each with To check or Checked and its notes.
  - In a draft each lesson can be edited: names (te/ta/hi drafts), key words, printed page, earlier lessons it needs, practice kind, the book's exercises with the app's answers beside them, example problems, description and worked examples, other exercises and pictures as words. "Checked" marks it ready; a lesson can also be removed.
  - Publish is enabled once every lesson is checked and the curriculum passes the file rules; until then it lists what stops it. A published curriculum is read only.
  - **New version** on a published curriculum copies it to a draft, "Copied from version N", with every lesson checked; a lesson that is then changed goes back to To check. One new version at a time; it can be discarded, after asking. Version 2 and later show their number wherever a curriculum is named (T-161). These kn, te, ta and hi strings are drafts for Monika.
- The kn, te, ta and hi strings of the curriculum pages are drafts for Monika (T-147).
- `GET /api/admin/lesson-feedback` (API only, no page) lists teachers' confirmations over A1's match as A1 eval cases, newest 500, `?from=YYYY-MM-DD` optional (T-102).
- Every admin page and every `/api/admin` route open only to a signed-in admin: a teacher whose phone is in the server's `Admin__Phones` (T-148, D-131). With none listed, nobody can open them.
- Signed out, an admin page shows **Sign in**, and after sign-in she is back on that page; a teacher who isn't an admin sees *This account can't open the admin pages* and **Log out** (T-148).
- Every admin page's nav ends with **Log out** (T-148).
- The demo's one-tap sign-in (`/demo`) is never an admin, even if the demo teacher's phone is listed (T-148, D-131).
- Locally the demo class teacher (`9000000000`) is an admin; on staging and prod only the phones in that server's setting are (T-148).
- The kn, te, ta and hi strings of the sign-in and "can't open" messages are drafts for Monika (T-148).

## Known gaps and drafts

- None beyond the draft strings above.

## Open tasks

Task files that name this screen:

```bash
grep -l "^| Screens | .*admin" docs/tasks/[TM]-*.md
```
