# T-202 · WhatsApp cost per message and a monthly total

| | |
|---|---|
| Status | Built, not merged |
| Issue | #380 |
| Owner | R |
| Screens | delivery, admin |
| Source | Rahul, 27 Nov 2026 (delivery list); `whatsapp-delivery-plan.md` §7 (cost); next to T-157's AI cost; S–M |

## What

Each template message costs money (Meta's utility rate for India); replies within 24 hours are free. Record the price per message from config (by category and country) on each sent delivery, or from Meta's pricing field in the status event once T-200 is in. Show the day's and month's total on the delivery log, beside the AI cost (T-157).

## Acceptance criteria

- Prices from config, dated; never in code.
- Free replies inside the 24-hour window count as zero.
- Totals computed in code.

## How it's tested

- Pure tests for the cost per message and the totals.

## Notes

- 27 Nov 2026: proposed.
- 17 Dec 2026: built. Each sent delivery keeps its price (`ParentDeliveries.Price`, migration `DeliveryPrice`): from `WhatsApp:Prices` when it goes, then from Meta's delivered status, which says whether it was billable and in which category. The delivery log shows the day's and the month's total (IST, following the class filter) and how many have no price.
- 17 Dec 2026: "replies within 24 hours are free" is no longer true. Since 1 Oct 2026 Meta charges for utility templates inside the window, and for replies there after the first 1,000 a month per number. So there is no "free" rule in our code: a template counts as zero only when Meta's status says it wasn't billable. The chat lesson's replies (T-106) aren't rows in the outbox and aren't counted; the page says so.
- 17 Dec 2026: the rupee prices are from third-party lists, not Meta's own page, which has no figures in its text. `[CONFIRM: Rahul]` against the rate card in WhatsApp Manager. Meta's page also says eligible Indian accounts must be billed in INR by 31 Dec 2026, or their messages stop from 1 Jan 2027: check the account's currency.
- 17 Dec 2026: the AI cost (T-157) stays on its own page: it is in dollars, so the two aren't added up. Checked on a local Postgres. Left: 360 px screenshots and axe; the new translations are drafts for Monika.
