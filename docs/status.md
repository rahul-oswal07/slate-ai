# Status and handoff

Read this first in any new session. Then the map in [`README.md`](README.md), then the task's file and the screen folders for the work in hand; `intent.md` and `spec.md` before changing behaviour.

**This file is project-level only:** the finale, the servers, the logins, what is next. It changes on a release, a change to a server or a change of priorities, not in every PR.

| For | Look in |
|---|---|
| What a screen does today, and its gaps | `screens/<screen>/status.md`, `areas/<area>/status.md` |
| What was done on a task, and when | the task's file in [`tasks/`](tasks/README.md) |
| Everything before 15 Nov | [`archive/status-history.md`](archive/status-history.md), [`archive/tasks-until-2026-11-15.md`](archive/tasks-until-2026-11-15.md) |

## Where things stand (20 Nov 2026)

- **Grand Finale was Wed 18 Nov** (Top 10, shortlisted 12 Nov; build stage submitted 31 Oct): 14 minutes (5 min slides, 3 min live demo, 6 min Q&A); presentation and demo links due **Mon 16 Nov**, so builds merge by **Sun 15 Nov**. Jury feedback, demo rules and guidelines: `hackathon-requirements.md` §5. Demo lesson: Nalikali Maths Part 1 p 4, more–less–equal (`design/curriculum.md`).
- **Finale build on `main`:** the Must rows T-87 to T-92, T-105 and T-108; T-93 (closed 15 Nov without the voice note, `Demo__SendOnApprove` on staging or the timed runs: an Approve and send button will replace them). Of the Should rows: T-101 (#211), T-107 (#206), part of T-96 (#207) and part of T-100 (#212).
- **Not on `main`:** Proposed and not approved: T-95, T-97 to T-99, T-102, T-103 and the rest of T-96 and T-100.
- **Repo:** https://github.com/rahul-oswal07/slate-ai (public, MIT). Merges to `main` deploy to staging; `v*` tags deploy to prod.
- **Staging** (https://slateai-staging.azurewebsites.net, the judges' guided demo at `/demo`): on `main`, which since 18 Nov has a class's curriculum from its own textbook (#310: T-145 to T-147, D-125): `/admin/curriculum` uploads a textbook, Claude (A10) drafts it, an admin checks and publishes it and moves classes to it. No curriculum is stored there yet, so every class follows the built-in one. Settings `Demo__TeacherPin`, `Demo__CoTeacherPin`, and WhatsApp (T-40): `Delivery__Channel=whatsapp`, `WhatsApp__AccessToken`, `WhatsApp__PhoneNumberId`; families' numbers are saved on `/admin/children` (D-114).
- **Prod** (https://slateai-prod.azurewebsites.net, the "real app"): on **`v1.8`** (tagged 17 Nov at #303: the lesson can't change once tonight's message has gone, and Reset today in Settings, T-143, D-124; it doesn't have the textbook curriculum of #310). `v1.7` was #300 (today's message for every lesson T-139, two WhatsApp numbers per family T-140, Under the hood on the admin pages T-142, and the lesson descriptions from the textbook with a minute-long voice note T-141; the DIKSHA links of T-138 are set on staging only, so prod's lessons have no video yet; `v1.6` was #290, everything from T-96 to T-137, including the weekly star T-125, today's message for add and subtract T-128, textbook lessons on WhatsApp T-132, past days behind an admin switch that is off T-134, and the catch-up fixes T-136 and T-137; `v1.5` was #252, T-122 to T-124; `v1.4` was #246, everything from T-81 to T-121; `v1.3` was #178, T-85). Judges' story, real date. Admin pages open without a key (D-112). The old `EveningMessages__LessonAudioWaitUntil` setting is still there but unused since `v1.3`; delete it after judging.
- **Logins:** Shobha `9000000000` (class teacher), Savitha `9123456789` and Monika `9123456788` (co-teachers), same class, on both servers. All use one PIN, which is on slide 14 of the submitted deck and not in the README. It equals the co-teacher PIN in `appsettings.Development.json`, so change the server PINs after judging (clear the stored `PinHash`; the seeder never overwrites one).
- **Hosting:** the app is one container on Azure App Service with Postgres and blob storage. Each server has one shared class.
- **Tests:** `verify.sh`, the Db suite and the e2e specs run in CI on every PR; the counts are in the CI run, not here. 12 existing e2e specs, no new ones (22 Oct rule).

## Next

1. **Check the evening message is approved on prod** (sign in as Shobha → Settings → Evening message): the wording is v4 (D-99), Reset doesn't approve it, and until she does no evening or today's message goes. Staging's is approved (14 Nov).
2. **Enter the DIKSHA link for Nalikali p 4** on staging's `/admin/lesson-links` (M-1, [finale prep](tasks/M-1-to-M-6-finale-prep.md)); built in T-94 ([task](tasks/T-94-diksha-link-per-lesson.md), D-106).
3. **Should rows**, if time is left, in this order: T-97 → T-98 → T-99 → T-102 → T-103 (T-95, T-96 and T-100 are done).
4. **T-104**, WhatsApp templates switched on (15 Nov, [task](tasks/T-104-whatsapp-own-templates.md)): Monika fixes the buttons' URL, submits the Tamil catch-up and the factual plain evening template (D-107); one real test send on staging. T-106 after the final. Where WhatsApp stands: [`areas/delivery/status.md`](areas/delivery/status.md).
5. Run the 6 demo steps once on prod (`v1.3` is deployed; the run hasn't been done yet), including the lesson audio: tick, approve within 5 minutes, and check the clip goes with the message.
6. **After judging:** change the server PINs; delete the unused `EveningMessages__LessonAudioWaitUntil` setting on prod; one Tonight's message card on Today (T-86, [task](tasks/T-86-tonights-message-card.md)).
7. **The textbook curriculum on prod** (#310, D-125): tag the next version when wanted. Follow-ups:
   - video links for a stored curriculum (built in T-160, not merged);
   - a hand-checked exercise list for a few pages, so the A10 eval can measure exercise accuracy (`quality.md` §2);
   - correcting a published curriculum (built in T-161 as a new version, not merged).

## Evidence

**Docs and evidence:** the README covers both ways to test, logins, sample inputs and a "For judges" table (T-65, T-77, T-79). User testing so far: P1 and P2 (teachers), P4 and P5 (parents), findings F-01–F-09, two mentor sessions (19 Oct education, 24 Oct technical) in `docs/user-testing.md`. Decisions are D-01 … D-99 in [`decisions/`](decisions/README.md).

## Roadmap

- Roadmap (D-70): a Families screen and consent editing (T8), per-language greetings, withdraw voice consent, real WhatsApp delivery, offline beyond attendance and voice notes.
