# T9 Sign in · status

What works today and what doesn't. No dated notes here: those go in the task's file ([`docs/tasks/`](../../tasks/README.md)).

Spec: [`spec.md`](spec.md)

## Built

- **Sign-in:** phone + PIN, lockout after 5 wrong PINs, 30-day session (T-47).
- A session ends when her PIN is changed on another phone (Profile, T-174) or reset on `/admin/teachers` (`Teachers.SessionVersion`, T-149, D-132).
- A teacher switched off on `/admin/teachers` can't sign in: she gets the same message as for a wrong PIN (T-151).
- **Forgot PIN?** says the school's admin gives a new one; there is no SMS. It opens by itself after a lockout, next to the time she can try again (T-175).
- A phone without an account locks after 5 wrong PINs too, so neither the message nor the lock says which numbers have one (T-175).
- The phone and PIN boxes have placeholders: "10-digit number" and "Your PIN" (T-96).
- Several teachers can share one class (D-79), and a teacher can be in several classes: the session lists each one, and she picks the class on Today (T-115). Monika is the main teacher of 3B and a co-teacher of the demo class 3A, so she signs in to two.
- Opened from an admin page (`/login?next=/admin/…`), sign-in goes back to that page afterwards, and an already signed-in teacher goes straight there; a `next` that isn't an `/admin` path is ignored (T-148, D-131).
- The header on sign-in has the name, tagline and language only; Log out is in the profile menu on the other screens (T-109).

## Known gaps and drafts

- All logins on a server share one PIN until it is changed after judging (see [`../../status.md`](../../status.md)).

## Open tasks

Task files that name this screen:

```bash
grep -l "^| Screens | .*T9-sign-in" docs/tasks/[TM]-*.md
```
