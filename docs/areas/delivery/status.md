# Delivery · status

What works today and what doesn't. No dated notes here: those go in the task's file ([`docs/tasks/`](../../tasks/README.md)).

Spec: [`spec.md`](spec.md)

## Built

- **WhatsApp (T-40, D-97, D-98): step 1 merged (#180), on staging with Meta's test number.** Token, phone number ID and one recipient (Rahul's phone, as Ravi) are set; the admin `hello_world` test send reached the phone from staging. Since 15 Nov the templates are approved in the "Test Messaging Account", which owns staging's new test number, and deliveries send them instead of `hello_world` (T-104). On 14 Nov Monika submitted `todays_lesson_link_v1`, `todays_lesson_chat_v1` and `catchup_link_v1` (en/kn/te/ta/hi, in review; the earlier `evening_absence_v1` / `catchup_ready_v1` were flagged as Marketing; wording in [`whatsapp-setup.md`](../../whatsapp-setup.md) §3).
- **Where the number comes from (T-118, T-123, D-114):** only the numbers saved on `/admin/children`; a family without one is skipped (`no-recipient`).
- **Two numbers per family (T-140, D-122):** every message is queued once per number (`ParentDeliveries.Recipient` 1 and 2) and each goes, retries and fails on its own; a number not saved at send time is skipped (`no-recipient`). The admin test send goes to each saved number. There is no server setting for numbers. Seeded numbers are never dialled; on Meta's test number only registered test phones get it.
- Today's message and the catch-up go as their approved templates (T-104 a, b): an evening message carrying an approved today's message sends `todays_lesson_link_v1` (child, lesson, page number); a catch-up sends `catchup_link_v1` (child, lesson names, pages with the word, e.g. "pages 4 and 6"); values are built by code from the curriculum in the family's language (`TemplateValues`).
- The templates' fixed text says "Nalikali Maths". A Maths textbook page fills them with the book after it, in the family's language: "…Nalikali Maths page 80 (Maths textbook).", with "Part 2" from part 2 on (T-132, D-119). A lesson in any other book, or without a name in the family's language, isn't sent (`no-values`).
- A ready lesson clip that she hasn't approved holds the class's evening message for 5 minutes, then the plain message goes (T-85).
- The weekly star (T-125, D-118): after 6 pm on Saturday once the register is in (or on Sunday, for a week whose Saturday had no school), the job sends `weekly_star_v1` ({{1}} the child's name) to each family whose child was present every school day, with consent Yes, not stopped, and only if she approved the star wording. Once per child per week.
- After 6 pm the job holds a class's evening messages while today's message is being written, and for 5 minutes while it is ready and not approved; then the plain message goes (T-111, D-100).
- **Step 2, today's message inside the chat (T-106): built behind `WhatsApp:ChatLesson:Enabled`, off by default.** When on, today's message goes as `todays_lesson_chat_v1` with "Send it here"; the tap reaches `/api/whatsapp/webhook` (signature checked with `WhatsApp:AppSecret`, each event once) and, from today's message approved at its version and within 24 hours of the tap, the family gets her greeting and the lesson (disclosure + concept as one voice note, D-127 proposed) as voice notes, one text, the picture question with reply buttons and the reason list. Taps land on Today like the family page's; `STOP` stops the family. Switch-on steps in T-106.

- **Job log (T-162):** the worker's four jobs (`SendJobs`) run one at a time, by the minute timer or by Run now on `/admin/jobs`, through the same `EveningSendWorker.RunJobAsync`. Each run is noted in `JobRuns`; failing to note one never stops a send.
- **Delivery statuses (T-200):** Meta's webhook marks a sent message delivered (with Meta's time) or failed (with Meta's code), and the delivery log shows it. Delivered wins over failed, and a repeated or late status changes nothing. Read isn't stored (D-20). It works with the chat lesson off.
- **Alerts (T-201, D-137):** after each minute's run the worker checks the day's sends and tells the team once per evening and kind: the access token was refused, more than 20% (and at least 3) failed, or nothing had gone by 18:30 though something should have. Shown on `/admin/jobs`, and emailed when the server has an address ([`whatsapp-setup.md`](../../whatsapp-setup.md) §6).
- **Cost (T-202):** each sent WhatsApp message keeps its price from `WhatsApp:Prices` (dated, by country and category), and Meta's delivered status corrects it. The delivery log shows the day's and the month's total, without tax. Not counted: the replies in the chat (T-106), which Meta charges for after the first 1,000 a month.
- **The webhook answers once `WhatsApp:AppSecret` and `WhatsApp:VerifyToken` are set** (404 until then). With the chat lesson off it takes statuses and what families write (STOP, START, anything else); taps do nothing.
- **Anything else a family writes (T-207):** text, a voice note or a photo gets one fixed reply per family and day: this number can't read messages, talk to the teacher, send STOP to stop. What they sent isn't read, stored or logged. Nothing goes to a family that stopped or hasn't consented.
- **START in the chat (T-206):** undoes the family's own STOP for every child of that number and confirms; consent No or No phone stays and gets no confirmation. Needs the webhook, like STOP.
- **Delivery log (T-154):** `/admin/deliveries` shows every row of the outbox for a day with why it was skipped or failed, and retries a failed one. `ParentDeliveries.LastTriedAt` is the time of the latest try.

## Known gaps and drafts

- No server has `WhatsApp:BusinessAccountId` set, so the setup check can't show the templates' approval yet (T-205).
- No server has an email address for alerts yet, and no real email has been sent. An app that is down can't send one either: only a check from outside would notice that.
- The prices in `WhatsApp:Prices` (utility ₹0.115, marketing ₹0.8631) come from third-party price lists: Meta's page has no rupee figures in its text. Check them against the rate card in Meta's WhatsApp Manager.
- The webhook isn't connected at Meta for any server, so every message stays "Sent" in the log and STOP typed in the chat isn't seen. Steps in [`whatsapp-setup.md`](../../whatsapp-setup.md) §5.
- WhatsApp is simulated unless `Delivery:Channel=whatsapp` (T-40).
- Step 2 (T-106) isn't switched on anywhere and hasn't been tried on a phone: it needs `todays_lesson_chat_v1` live at Meta, the app secret, the verify token and the webhook set up. In the chat the picture question is written ("47 ? 52"), not drawn.
- The plain evening message has no approved template, so it isn't sent over WhatsApp; those families keep the demo chat (D-107).
- A Tamil catch-up isn't sent over WhatsApp: `catchup_link_v1` has no ta version yet.
- The weekly star isn't sent over WhatsApp in any language yet: `weekly_star_v1` is in review (English submitted 15 Nov). Once Meta approves a language, add it with `WhatsApp__WeeklyStar__Languages__en=en` (T-125).
- The approved buttons' URL has a stray `{{1}}` before the token; the family page reads past it until Monika fixes the templates (T-104).

## Open tasks

Task files that name this area:

```bash
grep -l "^| Screens | .*delivery" docs/tasks/[TM]-*.md
```
