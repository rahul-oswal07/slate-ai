# T-200 · Delivery statuses from Meta on each message

| | |
|---|---|
| Status | Built, not merged |
| Issue | #378 |
| Owner | R |
| Screens | delivery, admin |
| Source | Rahul, 27 Nov 2026 (delivery list); T-106 webhook ignores statuses; D-20 (never message opens); feeds T-154; M |

## What

Today "sent" means Meta accepted the request, not that the phone got it. Meta posts sent, delivered, read and failed updates to the webhook (`/api/whatsapp/webhook`), and they're ignored. Store **delivered** and **failed** (with Meta's error code) on the `ParentDeliveries` row, so the delivery log (T-154) can say "delivered 18:02" or why it failed.

**Read** isn't stored: D-20 says message opens are never a measure. Changing that needs a decision.

## Acceptance criteria

- Each status event is handled once (signature checked, idempotent per event ID, as the chat taps are).
- Out-of-order events never move a row backwards (failed after delivered stays delivered).
- Webhook works with `WhatsApp:ChatLesson:Enabled` off too (statuses arrive for every template).
- `docs/database.md` updated with the migration.

## How it's tested

- API tests with recorded webhook payloads: delivered, failed, duplicate, out of order, bad signature.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. The webhook now marks the outbox row delivered (`DeliveredAt`, migration `DeliveryDeliveredAt`) or failed with Meta's code, and the delivery log says "Delivered 6:02 PM" or why not. "Handled once" comes from the update itself, which only moves a row forward, so no event IDs are stored. "read" counts as delivered, because Meta may leave "delivered" out when the chat is open; nothing stores that it was read (D-20).
- 17 Dec 2026: each send carries the row's ID, so a status finds its row even when our send timed out. A delivered one then settles the row and it isn't sent twice.
- 17 Dec 2026: the webhook used to answer 404 with the chat lesson off. It now answers once the app secret and verify token are set. STOP and START then count too, with the chat lesson still off.
- 17 Dec 2026: checked with webhook tests, and on a local Postgres with signed events (forged, failed, delivered, late, repeated, before our own write). Not tried with a real message from Meta: the webhook isn't connected on any server (steps in `docs/whatsapp-setup.md` §5). Left: 360 px screenshots and axe on the delivery log; the new translations are drafts for Monika.
