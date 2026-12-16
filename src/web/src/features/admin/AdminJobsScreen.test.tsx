import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { AdminJobsScreen } from './AdminJobsScreen'
import type { AdminJob, AdminJobs, Tonight } from './useJobs'

const i18n = initI18n()
const none = { sent: 0, held: 0, skipped: 0, failed: 0 }

const job = (name: AdminJob['job'], extra: Partial<AdminJob> = {}): AdminJob => ({
  job: name, ranAt: '2026-10-20T13:30:00Z', didAt: null, last: none, nextAt: '2026-10-20T13:31:00Z', due: true, ...extra,
})

const tonight = (state: Tonight['state'], extra: Partial<Tonight> = {}): Tonight => ({
  state, reason: null, until: null, absent: 3, families: 2, sent: 0, ...extra,
})

const page: AdminJobs = {
  running: true,
  stuck: false,
  date: '2026-10-20',
  sendsAt: '18:00:00',
  jobs: [
    job('evening', { didAt: '2026-10-20T12:30:00Z', last: { sent: 5, held: 1, skipped: 2, failed: 0 } }),
    job('catchUps'),
    job('weeklyStar', { ranAt: null, due: false, nextAt: '2026-10-24T12:30:00Z' }),
    job('deliveries'),
  ],
  classes: [
    { classId: 'a', tonight: tonight('sent', { sent: 2 }) },
    { classId: 'b', tonight: tonight('held', { reason: 'todaysReady', until: '2026-10-20T13:35:00Z' }) },
  ],
  alerts: [],
  alertsByEmail: true,
}

const roster = {
  classes: [
    { id: 'a', label: 'Shobha · Grade 3', name: '3A', demo: false, children: [] },
    { id: 'b', label: 'Meena · Grade 3', name: '3B', demo: false, children: [] },
  ],
}

function stubApi(jobs: AdminJobs, run: unknown = { ran: true, due: true, outcome: { ...none, sent: 1 } }) {
  const posts: { url: string; body: unknown }[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn<typeof globalThis.fetch>(async (input, init) => {
      const url = String(input)
      if (init?.method === 'POST') {
        posts.push({ url, body: JSON.parse(String(init.body)) })
        return Response.json(run)
      }
      return Response.json(url === '/api/admin/jobs' ? jobs : roster)
    }),
  )
  return posts
}

function renderScreen() {
  render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter initialEntries={['/admin/jobs']}>
        <AdminJobsScreen />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const card = async (heading: string) => within((await screen.findByRole('heading', { name: heading })).closest('li') as HTMLElement)

describe('AdminJobsScreen (T-162)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('lists the alerts the team got, with whether the email went (T-201)', async () => {
    const alert = { date: '2026-10-20', raisedAt: '2026-10-20T12:31:00Z', missed: 4, total: 9, error: 'graph-131026', emailedAt: '2026-10-20T12:32:00Z', emailTries: 1 }
    stubApi({
      ...page,
      alertsByEmail: false,
      alerts: [{ ...alert, kind: 'manyFailed' }, { ...alert, date: '2026-10-19', kind: 'nothingSent', error: null, emailedAt: null, emailTries: 3 }],
    })
    renderScreen()

    const failed = within((await screen.findByText('4 of 9 messages failed.')).closest('li') as HTMLElement)
    expect(failed.getByText(/6:01 pm · graph-131026 · emailed .*6:02 pm/)).toBeInTheDocument()
    const nothing = within(screen.getByText('Nothing had gone to families by then. Waiting: 4.').closest('li') as HTMLElement)
    expect(nothing.getByText(/6:01 pm · the email could not be sent/)).toBeInTheDocument()
    expect(screen.getByText(/This server has no email address for alerts/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Open the delivery log' })).toHaveAttribute('href', '/admin/deliveries')
  })

  it('says where each class’s messages are tonight and what holds them, in school time', async () => {
    stubApi(page)
    renderScreen()

    const shobha = within((await screen.findByText(/3A/)).closest('li') as HTMLElement)
    expect(shobha.getByText('Sent to 2 families.')).toBeInTheDocument()
    const meena = within(screen.getByText(/3B/).closest('li') as HTMLElement)
    expect(meena.getByText('Waiting for the teacher to approve today’s message.')).toBeInTheDocument()
    expect(meena.getByText(/Goes without it at 20 Oct 2026, 7:05 pm/)).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows each job’s last run, what it last did and when it runs next', async () => {
    stubApi(page)
    renderScreen()

    const evening = await card('Evening messages')
    expect(evening.getByText(/7:00 pm/)).toBeInTheDocument()
    expect(evening.getByText(/6:00 pm: 5 sent · 1 class waiting · 2 skipped/)).toBeInTheDocument()
    const star = await card('Weekly star')
    expect(star.getByText('Not yet')).toBeInTheDocument()
    expect(star.getByText(/24 Oct 2026, 6:00 pm/)).toBeInTheDocument()
    expect(star.getByRole('button', { name: 'Run now: Weekly star' })).toBeDisabled()
    expect(star.getByText('Not its time yet.')).toBeInTheDocument()
    expect((await card('Reading textbooks')).getByRole('link')).toHaveAttribute('href', '/admin/curriculum')
  })

  it('Run now runs that job once and says what it did', async () => {
    const posts = stubApi(page)
    renderScreen()

    const evening = await card('Evening messages')
    await userEvent.click(evening.getByRole('button', { name: 'Run now: Evening messages' }))

    expect(await evening.findByText('Done: 1 sent.')).toBeInTheDocument()
    expect(posts).toEqual([{ url: '/api/admin/jobs/evening/run', body: { clientRequestId: expect.any(String) as string } }])
  })

  it('warns when the jobs stopped or are switched off', async () => {
    stubApi({ ...page, stuck: true })
    renderScreen()
    expect(await screen.findByRole('alert')).toHaveTextContent('haven’t run for 5 minutes')
  })
})
