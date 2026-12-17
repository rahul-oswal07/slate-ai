import { QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { AdminDeliveriesScreen } from './AdminDeliveriesScreen'
import type { Delivery, DeliveryLog, TemplateStatuses, WhatsAppSetup } from './useDeliveries'

const i18n = initI18n()

const delivery = (id: string, over: Partial<Delivery>): Delivery => ({
  id, classId: 'k1', kind: 'evening', childId: id, rollNo: 4, firstName: 'Ravi', slot: 1, phone: '98•••••644', status: 'sent',
  channel: 'whatsapp', error: null, attempts: 1, queuedAt: '2026-12-16T12:30:00Z', lastTriedAt: '2026-12-16T12:31:00Z',
  sentAt: '2026-12-16T12:31:00Z', deliveredAt: null, ...over,
})

const child = (id: string, firstName: string, phone: string | null) => ({
  id, rollNo: 1, firstName, homeLanguage: 'kn', consent: 'yes', stopped: false, phone, phone2: null, languageChanged: false,
})

const allSet: WhatsAppSetup = {
  channel: 'whatsapp', accessTokenSet: true, phoneNumberIdSet: true, appSecretSet: true, verifyTokenSet: true, chatLesson: true,
  lastWebhookAt: '2026-12-15T13:00:00Z',
  templates: [
    { kind: 'evening', name: null, languages: [] },
    { kind: 'todays', name: 'todays_lesson_link_v1', languages: ['en', 'kn'] },
  ],
}

const notAsked: TemplateStatuses = { state: 'notSet', checkedAt: '2026-12-16T12:00:00Z', templates: [], others: [] }

const noCost: DeliveryLog['cost'] = {
  currency: 'INR', day: { amount: 0, messages: 0, unpriced: 0 }, month: { amount: 0, messages: 0, unpriced: 0 },
}

function stubApi(deliveries: Delivery[], { retryStatus = 204, setup = allSet, cost = noCost, templates = notAsked } = {}) {
  let rows = deliveries
  const calls: { method: string; url: string; body: unknown }[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn<typeof globalThis.fetch>(async (input, init) => {
      const url = String(input)
      calls.push({ method: init?.method ?? 'GET', url, body: init?.body ? JSON.parse(String(init.body)) : null })
      if (url.endsWith('/retry')) {
        if (retryStatus === 204) {
          rows = rows.map((d) => (url.includes(d.id) ? { ...d, status: 'sent', error: null } : d))
        }
        return new Response(null, { status: retryStatus })
      }
      if (url === '/api/admin/whatsapp/test') {
        return Response.json({ outcome: 'failed', error: 'graph-190', numbers: [{ slot: 1, outcome: 'failed', error: 'graph-190' }] })
      }
      if (url === '/api/admin/whatsapp/setup') {
        return Response.json(setup)
      }
      if (url === '/api/admin/whatsapp/templates') {
        return Response.json(templates)
      }
      if (url === '/api/admin/children') {
        return Response.json({
          classes: [{ id: 'k1', label: 'Shobha · Grade 3', name: '3A', demo: false, children: [child('c1', 'Meena', null), child('c4', 'Ravi', '+919876543644')] }],
        })
      }
      return Response.json({ date: '2026-12-16', deliveries: rows, cost })
    }),
  )
  render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter>
        <AdminDeliveriesScreen />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return { calls }
}

describe('AdminDeliveriesScreen (T-154)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('says when Meta delivered it, and in words why a phone did not get it (T-200)', async () => {
    stubApi([
      delivery('d1', { deliveredAt: '2026-12-16T12:32:00Z' }),
      delivery('d2', { slot: 2 }),
      delivery('d3', { firstName: 'Meena', status: 'failed', error: 'graph-131026' }),
    ])

    expect(await screen.findByText('2 sent · 1 delivered · 0 waiting · 0 skipped · 1 failed')).toBeInTheDocument()
    expect(screen.getByText(/^Delivered 6:02.PM$/)).toBeInTheDocument()
    expect(screen.getByText('Sent')).toBeInTheDocument()
    expect(screen.getByText("Failed: this number can't get WhatsApp messages (131026)")).toBeInTheDocument()
  })

  it("adds up the day's and the month's cost, and says what is left out (T-202)", async () => {
    stubApi([delivery('d1', {})], {
      cost: {
        currency: 'INR', day: { amount: 0.23, messages: 2, unpriced: 0 }, month: { amount: 1023.8631, messages: 204, unpriced: 3 },
      },
    })

    expect(await screen.findByText('WhatsApp cost: ₹0.23 this day · ₹1,023.86 in December 2026')).toBeInTheDocument()
    expect(screen.getByText(/without tax.*It leaves out 3 messages without a price\.$/)).toBeInTheDocument()
  })

  it('says nothing about cost while nothing has gone by WhatsApp that month', async () => {
    stubApi([delivery('d1', { status: 'skipped', error: 'demo', channel: 'demo' })])

    expect(await screen.findByText('Skipped: demo mode sends nothing to phones')).toBeInTheDocument()
    expect(screen.queryByText(/WhatsApp cost/)).not.toBeInTheDocument()
  })

  it('shows what became of each message, with the reason in words or the code of Meta', async () => {
    stubApi([
      delivery('d1', {}),
      delivery('d2', { slot: 2, phone: null, status: 'skipped', error: 'no-recipient' }),
      delivery('d3', { firstName: 'Meena', kind: 'catchUp', status: 'failed', error: 'graph-131047', attempts: 3 }),
    ])

    expect(await screen.findByText('1 sent · 0 waiting · 1 skipped · 1 failed')).toBeInTheDocument()
    expect(screen.getByLabelText('Day')).toHaveValue('2026-12-16')
    expect(screen.getByText('Skipped: no number saved')).toBeInTheDocument()
    const failed = screen.getByText('4 · Meena · Catch-up').closest('li') as HTMLElement
    expect(within(failed).getByText('Failed: graph-131047')).toBeInTheDocument()
    expect(within(failed).getByText(/Queued 6:00.PM · tried 3 times, last 6:01.PM · by WhatsApp/)).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: /^Retry/ })).toHaveLength(1)
  })

  it('Retry sends the failed message again and shows what became of it', async () => {
    const user = userEvent.setup()
    const { calls } = stubApi([delivery('d3', { status: 'failed', error: 'timeout' })])

    await user.click(await screen.findByRole('button', { name: "Retry the message to Ravi's number 1" }))

    expect(await screen.findByText('1 sent · 0 waiting · 0 skipped · 0 failed')).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST')).toMatchObject({
      url: '/api/admin/deliveries/d3/retry',
      body: { clientRequestId: expect.any(String) },
    })
  })

  it('a refused Retry says so', async () => {
    const user = userEvent.setup()
    stubApi([delivery('d3', { status: 'failed', error: 'timeout' })], { retryStatus: 409 })

    await user.click(await screen.findByRole('button', { name: /^Retry/ }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not retry. It may have been sent already. Check the list.')
  })

  it('asks for the chosen day and class', async () => {
    const user = userEvent.setup()
    const { calls } = stubApi([])

    expect(await screen.findByText('No messages were queued on this day.')).toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Day'), { target: { value: '2026-12-14' } })
    await user.selectOptions(screen.getByLabelText('Class'), '3A · Shobha · Grade 3')

    await waitFor(() => expect(calls.at(-1)?.url).toBe('/api/admin/deliveries?date=2026-12-14&classId=k1'))
  })

  it('sends a test message only to a family with a saved number and shows what WhatsApp said', async () => {
    const user = userEvent.setup()
    const { calls } = stubApi([])

    const select = await screen.findByLabelText("Child's family")
    await screen.findByRole('option', { name: 'Ravi · 3A · Shobha · Grade 3' })
    expect(within(select).queryByRole('option', { name: /Meena/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Send test message' })).toBeDisabled()
    await user.selectOptions(select, 'c4')
    await user.click(screen.getByRole('button', { name: 'Send test message' }))

    expect(await screen.findByText('Number 1: Failed: graph-190')).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST')).toMatchObject({ url: '/api/admin/whatsapp/test', body: { childId: 'c4' } })
  })

  it('shows what is set up for WhatsApp and which languages each message goes in (T-156)', async () => {
    stubApi([])

    const section = (await screen.findByRole('heading', { level: 2, name: 'WhatsApp setup on this server' })).closest('section') as HTMLElement
    expect(await within(section).findByText('Messages go to phones by WhatsApp.')).toBeInTheDocument()
    expect(within(section).getByText('Access token: set')).toBeInTheDocument()
    expect(within(section).getByText(/Last tap or reply from a family: Dec 15, 2026, 6:30.PM/)).toBeInTheDocument()
    expect(within(section).getByText('English, Kannada')).toBeInTheDocument()
    expect(within(section).getByText('Not sent by WhatsApp yet')).toBeInTheDocument()
  })

  it('says what each missing setting stops (T-156)', async () => {
    stubApi([], {
      setup: {
        ...allSet, channel: 'demo', accessTokenSet: false, phoneNumberIdSet: false, appSecretSet: false, verifyTokenSet: false,
        chatLesson: false, lastWebhookAt: null,
      },
    })

    expect(await screen.findByText('Demo mode: nothing goes to phones.')).toBeInTheDocument()
    expect(screen.getByText('Access token: not set. No message can be sent.')).toBeInTheDocument()
    expect(screen.getByText('App secret: not set. Delivery reports and replies from families are refused.')).toBeInTheDocument()
    expect(screen.getByText("Verify token: not set. WhatsApp can't connect replies to this server.")).toBeInTheDocument()
    expect(screen.getByText('No tap or reply from a family has come in yet.')).toBeInTheDocument()
  })

  it('says which templates WhatsApp has approved and flags the two kinds of mismatch (T-205)', async () => {
    stubApi([], {
      templates: {
        state: 'ok', checkedAt: '2026-12-16T12:00:00Z', others: ['evening_absence_v1'],
        templates: [{
          kind: 'todays', name: 'todays_lesson_link_v1',
          languages: [
            { language: 'en', status: 'approved', sent: true, problem: null },
            { language: 'kn', status: 'paused', sent: true, problem: 'notApproved' },
            { language: 'mr', status: 'approved', sent: false, problem: 'unused' },
            { language: 'ta', status: 'in_appeal', sent: false, problem: null },
          ],
        }],
      },
    })

    expect(await screen.findByText(/^Approval checked with WhatsApp at 5:30.PM\.$/)).toBeInTheDocument()
    expect(screen.getByText('English: approved.')).toBeInTheDocument()
    expect(screen.getByText('Kannada: paused. The app sends it, so these messages fail.')).toBeInTheDocument()
    expect(screen.getByText("mr: approved. The app doesn't send it.")).toBeInTheDocument()
    expect(screen.getByText('Tamil: in_appeal.')).toBeInTheDocument()
    expect(screen.getByText('Approved at WhatsApp but unknown to the app: evening_absence_v1')).toBeInTheDocument()
  })

  it('still lists the languages when WhatsApp refuses to show its templates (T-205)', async () => {
    stubApi([], { templates: { ...notAsked, state: 'refused' } })

    expect(await screen.findByText(/^WhatsApp refused to show the templates\./)).toBeInTheDocument()
    expect(screen.getByText('English, Kannada')).toBeInTheDocument()
  })
})
