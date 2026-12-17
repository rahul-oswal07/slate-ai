import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n } from '../../i18n'
import { db } from '../../offline/db'
import { fakeApi, renderApp, teacher } from '../../test/renderApp'
import { istToday } from './schoolTime'
import type { FamilyUpdate } from './useSinceYesterday'

const i18n = initI18n()
const url = `/api/classes/${teacher.classId}/since-yesterday`

const update = (firstName: string, overrides: Partial<FamilyUpdate> = {}): FamilyUpdate => ({
  childId: `id-${firstName}`, firstName, date: '2026-10-21', at: '2026-10-21T14:00:00Z', kind: 'stopped', ...overrides,
}) as FamilyUpdate

/** Today, with its register, so the whole screen settles. */
function setup(updates: FamilyUpdate[] | 'offline') {
  const date = istToday()
  return fakeApi({
    'GET /api/me': () => ({ status: 200, body: teacher }),
    [`GET /api/classes/${teacher.classId}/attendance/${date}`]: () => ({
      status: 200,
      body: {
        date, status: 'sats', receivedAt: `${date}T09:00:00+05:30`, corrected: false, satsDiffers: false, syncAt: null,
        retryAt: null, absentChildIds: [], children: [{ id: 'id-Ravi', rollNo: 1, firstName: 'Ravi' }],
      },
    }),
    [`GET ${url}`]: () => (updates === 'offline' ? 'offline' : { status: 200, body: { since: '2026-10-20T18:30:00Z', updates } }),
    [`POST ${url}/opened`]: () => ({ status: 204 }),
  })
}

describe('Since yesterday on Today (T-164)', () => {
  beforeEach(async () => {
    localStorage.clear()
    await db.snapshots.clear()
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('says what each family did, with the level, and opens the child in that week', async () => {
    const calls = setup([
      update('Ravi', { kind: 'picture', level: 'needsHelp' }),
      update('Deepa', { kind: 'catchUp', level: 'gotIt' }),
      update('Chetan', { kind: 'reason', category: 'unwell' }),
      update('Asha'),
    ])
    renderApp('/')

    const card = await screen.findByRole('region', { name: 'Since yesterday' })
    expect(within(card).getByText('4 updates')).toBeInTheDocument()
    expect(within(card).getAllByRole('link').map((link) => link.textContent)).toEqual([
      'Ravi: answered Wed’s picture questionNeeds help',
      'Deepa: answered the catch-upGot it',
      'Chetan: away Wed, Unwell',
      'Asha: the family stopped messages',
    ])
    expect(within(card).getAllByRole('link')[0]).toHaveAttribute('href', '/missed/id-Ravi?week=2026-10-19')
    expect(within(card).queryByRole('button')).not.toBeInTheDocument()
    await waitFor(() => expect(calls.filter((c) => c.key === `POST ${url}/opened`)).toHaveLength(1))
  })

  it('names the lesson a family needs help with, never a number to call (T-181)', async () => {
    setup([update('Ravi', { kind: 'help', category: 'callMe', competencyIds: ['M3.ADD.CARRY'] })])
    renderApp('/')

    const card = await screen.findByRole('region', { name: 'Since yesterday' })
    expect(within(card).getByRole('link')).toHaveTextContent('Ravi: needs help: Please call meM3.ADD.CARRY')
  })

  it('shows four and the rest after See all', async () => {
    setup(['A', 'B', 'C', 'D', 'E', 'F'].map((name) => update(name)))
    renderApp('/')

    const card = await screen.findByRole('region', { name: 'Since yesterday' })
    expect(within(card).getAllByRole('link')).toHaveLength(4)
    await userEvent.click(within(card).getByRole('button', { name: 'See all 6 updates' }))
    expect(within(card).getAllByRole('link')).toHaveLength(6)
  })

  it('shows no card when nothing happened', async () => {
    const calls = setup([])
    renderApp('/')

    await waitFor(() => expect(calls.map((c) => c.key)).toContain(`POST ${url}/opened`))
    expect(screen.queryByText('Since yesterday')).not.toBeInTheDocument()
  })

  it('offline, shows the last copy', async () => {
    setup([update('Ravi')])
    const first = renderApp('/')
    await screen.findByRole('region', { name: 'Since yesterday' })
    first.unmount()
    setup('offline')
    renderApp('/')

    expect(await screen.findByText(/the family stopped messages/)).toBeInTheDocument()
  })
})
