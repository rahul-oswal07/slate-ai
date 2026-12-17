# D-133 · Families' consent is marked on the admin children page

| | |
|---|---|
| Status | Accepted |
| Owner | Rahul (left to Claude, 16 Dec 2026) |
| Gate | T-153 |
| Screens | admin, T10-settings |

## Decision

Consent came only from the seed (D-70). It has to be editable somewhere: next to the numbers on `/admin/children`, or on the teacher's own T8 *Families and consent* page that Monika designed (`docs/design/T8-families.md`).

## Recommendation

- On `/admin/children`: Yes, No or No phone per child, as the paper form says, saved at once with when and who (`Children.ConsentChangedAt`, `ConsentChangedBy`). An admin is a signed-in teacher (D-131), and the numbers are already there.
- T8 stays as designed, for later. The card says the list is shown to no one but the teacher; this page shows it to admins too. Tell Monika.
- It changes nothing about the rules: every send still needs Yes and no stop by the family, checked again when a queued message goes. Only the family undoes their own stop (D-30).
- A consent set here survives the demo Reset, like the saved numbers (D-110): otherwise a family marked No would be back at the seed's Yes with a real number.

## Notes

- 16 Dec 2026: built in T-153. `DemoResetDbTests` expected Reset to undo a consent change, from when consent could only come from the seed; it now expects the change to stay.
- Open, not changed here: the demo Reset still clears a family's own stop (D-19), also for a child with a real saved number, so that family would get messages again. `[CONFIRM: Rahul]`
