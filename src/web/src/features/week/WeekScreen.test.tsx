import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n } from '../../i18n'
import { saveSnapshot } from '../../offline/db'
import { fakeApi, renderApp, teacher, type FakeRoute } from '../../test/renderApp'
import { curriculum, ledger } from '../missed/fixtures'
import { istToday } from '../today/schoolTime'
import type { ReturnSpeed, Week } from './types'

const i18n = initI18n()
const today = istToday()
const weekUrl = `/api/classes/${teacher.classId}/week/${today}`

const speed = (o: Partial<ReturnSpeed>): ReturnSpeed => ({
  from: '2026-10-19',
  to: '2026-10-24',
  oneDay: 0,
  twoDays: 0,
  threeDays: 0,
  fourPlusDays: 0,
  backWithinTwoDays: 0,
  total: 0,
  ...o,
})

/** The card's example (T6 §7): this week 7, 3, 1, 1 → 10 of 12; last week 5, 4, 2, 2 → 9 of 13. */
function week(overrides: Partial<Week> = {}): Week {
  return {
    from: '2026-10-19',
    to: '2026-10-24',
    empty: false,
    thisWeek: speed({ oneDay: 7, twoDays: 3, threeDays: 1, fourPlusDays: 1, backWithinTwoDays: 10, total: 12 }),
    lastWeek: speed({ from: '2026-10-12', to: '2026-10-17', oneDay: 5, twoDays: 4, threeDays: 2, fourPlusDays: 2, backWithinTwoDays: 9, total: 13 }),
    reasons: { unwell: 3, travelOrWork: 1, festival: 2, neededAtHome: 0, other: 1, notGiven: 5 },
    nudge: {
      lessonId: 'lesson-1',
      date: '2026-10-20',
      competencyIds: ['M3.SUB.BORROW'],
      n: 6,
      total: 36,
      minutes: 10,
      nextCompetencyId: 'M3.ADD.CARRY',
    },
    decision: null,
    ...overrides,
  }
}

function setup(current: () => Week | 'offline', extra: Record<string, FakeRoute> = {}) {
  return fakeApi({
    'GET /api/me': () => ({ status: 200, body: teacher }),
    [`GET /api/classes/${teacher.classId}/curriculum`]: () => ({ status: 200, body: curriculum }),
    [`GET /api/classes/${teacher.classId}/packages`]: () => ({ status: 200, body: { weekOf: today, packages: [] } }),
    [`GET ${weekUrl}`]: () => {
      const value = current()
      return value === 'offline' ? 'offline' : { status: 200, body: value }
    },
    ...extra,
  })
}

describe('WeekScreen (T6)', () => {
  const stars = { finished: false, schoolDays: 3, children: [{ childId: 'c1', rollNo: 3, firstName: 'Asha' }] }

  beforeEach(async () => {
    localStorage.clear()
    await i18n.changeLanguage('en')
  })

  afterEach(() => {
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
  })

  it('stars: the card shows after the reasons, and also in a week with no absences', async () => {
    setup(() => week({ stars }))
    renderApp('/week')
    expect(await screen.findByRole('heading', { name: 'Stars this week' })).toBeInTheDocument()

    setup(() => week({ empty: true, stars }))
    renderApp('/week')
    expect(await screen.findByText('No absences this week.')).toBeInTheDocument()
    expect((await screen.findAllByRole('heading', { name: 'Stars this week' })).length).toBeGreaterThan(0)
  })

  it('stars: no card when the week has none', async () => {
    setup(() => week({ stars: null }))
    renderApp('/week')
    await screen.findByText('10 of 12')
    expect(screen.queryByRole('heading', { name: /^Stars/ })).not.toBeInTheDocument()
  })

  it('return speed: headline, sentence and the screen-reader table show the same numbers for both weeks', async () => {
    setup(() => week())
    renderApp('/week')

    expect(await screen.findByRole('heading', { level: 1, name: 'This week' })).toHaveFocus()
    expect(await screen.findByText('19–24 October')).toBeInTheDocument()
    const card = screen.getByRole('region', { name: 'How quickly children came back' })
    expect(within(card).getByText('10 of 12')).toBeInTheDocument()
    expect(card).toHaveTextContent('absent children were back within 2 school days. Last week: 9 of 13.')
    const table = within(card).getByRole('table', { name: 'Absent children by days away' })
    const rows = within(table).getAllByRole('row').slice(1).map((r) => r.textContent)
    expect(rows).toEqual(['1 day75', '2 days34', '3 days12', '4+ days12'])
  })

  it('reasons: a count per category and “Not given”, never a name; a category nobody gave is hidden (T-99)', async () => {
    setup(() => week())
    renderApp('/week')

    const card = await screen.findByRole('region', { name: 'Reasons (from parents)' })
    expect(within(card).getAllByRole('listitem').map((li) => li.textContent)).toEqual([
      'Unwell3',
      'Family travel or work1',
      'Festival or function2',
      'Other1',
      'Not given5',
    ])
    expect(card).toHaveTextContent('Only for you. Not sent to anyone.')
  })

  it('return speed: a length of absence nobody had, this week or last, is not drawn (T-99)', async () => {
    setup(() =>
      week({
        thisWeek: speed({ oneDay: 2, twoDays: 0, threeDays: 0, fourPlusDays: 0, backWithinTwoDays: 2, total: 2 }),
        lastWeek: speed({ twoDays: 1, backWithinTwoDays: 1, total: 1 }),
      }),
    )
    renderApp('/week')

    const card = await screen.findByRole('region', { name: 'How quickly children came back' })
    const table = within(card).getByRole('table', { name: 'Absent children by days away' })
    expect(within(table).getAllByRole('row').slice(1).map((r) => r.textContent)).toEqual(['1 day20', '2 days01'])
  })

  it('headline: “N away · N got it · N need help” from the ledger, with the level icons (T-99, D-130)', async () => {
    setup(() => week(), {
      [`GET /api/classes/${teacher.classId}/ledger`]: () => ({ status: 200, body: ledger() }),
    })
    renderApp('/week')

    // Ravi and Asha were away; Ravi needs help with one lesson; Asha's catch-up hasn't gone.
    const away = await screen.findByText('2 away')
    const headline = away.closest('p')
    expect(headline?.textContent).toBe('2 away·0 got it·1 needs help')
    expect(screen.getByText('1 needs help').querySelector('svg')).not.toBeNull()
    expect(screen.getByText('1 needs help')).toHaveClass('text-level-needs-help')
    // It comes before the chart.
    const chart = screen.getByRole('region', { name: 'How quickly children came back' })
    expect(headline?.compareDocumentPosition(chart)).toBe(Node.DOCUMENT_POSITION_FOLLOWING)
  })

  it('helpful: yes and no per message, never who; no card when nobody answered (T-182)', async () => {
    setup(() =>
      week({
        helpful: [
          { kind: 'todays', date: '2026-10-20', competencyIds: ['M3.SUB.BORROW'], yes: 3, no: 1 },
          { kind: 'catchUp', date: '2026-10-19', competencyIds: ['M3.ADD.CARRY'], yes: 0, no: 2 },
        ],
      }),
    )
    const { unmount } = renderApp('/week')

    const card = await screen.findByRole('region', { name: 'Was it helpful? (from parents)' })
    const rows = within(card).getAllByRole('listitem')
    expect(rows).toHaveLength(2)
    expect(rows[0]).toHaveTextContent(/^Tue.+3 yes · 1 no$/)
    expect(rows[1]).toHaveTextContent(/^Weekly catch-up.+0 yes · 2 no$/)
    unmount()

    setup(() => week({ helpful: [] }))
    renderApp('/week')
    await screen.findByText('10 of 12')
    expect(screen.queryByRole('region', { name: /helpful/ })).not.toBeInTheDocument()
  })

  it('headline: none without the ledger', async () => {
    setup(() => week())
    renderApp('/week')
    await screen.findByText('10 of 12')
    expect(screen.queryByText(/^\d+ away$/)).toBeNull()
  })

  it('nudge: the sentence uses the counted numbers and lesson names; Plan recap stores it, Change reopens', async () => {
    let current = week()
    const calls = setup(() => current, {
      [`PUT ${weekUrl}/pacing`]: ({ body }) => {
        current = { ...current, decision: (body as { decision: 'recap' | 'skip' }).decision }
        return { status: 200, body: current }
      },
    })
    renderApp('/week')

    const panel = await screen.findByRole('region', { name: 'Before next week' })
    await waitFor(() =>
      expect(panel).toHaveTextContent(
        '6 of 36 children missed Subtraction with borrowing. Recap 10 minutes before Addition with carrying.',
      ),
    )
    await userEvent.click(within(panel).getByRole('button', { name: 'Plan recap' }))

    expect(await within(panel).findByText('We’ll remind you on Today next week.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByTestId('announcer')).toHaveTextContent('We’ll remind you on Today next week.'))
    await userEvent.click(within(panel).getByRole('button', { name: 'Change' }))
    await userEvent.click(within(panel).getByRole('button', { name: 'Not this week' }))

    expect(await within(panel).findByText('OK. Skipped this week.')).toBeInTheDocument()
    const puts = calls.filter((c) => c.key === `PUT ${weekUrl}/pacing`).map((c) => c.body)
    expect(puts).toMatchObject([
      { decision: 'recap', lessonId: 'lesson-1' },
      { decision: 'skip', lessonId: 'lesson-1' },
    ])
  })

  it('no nudge: most children are on track', async () => {
    setup(() => week({ nudge: null }))
    renderApp('/week')

    expect(await screen.findByText('Most children are on track. No recap needed this week.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Plan recap' })).toBeNull()
  })

  it('no absences: says so, with no comparison', async () => {
    setup(() => week({ empty: true, nudge: null, thisWeek: speed({}) }))
    renderApp('/week')

    expect(await screen.findByText('No absences this week.')).toBeInTheDocument()
    expect(screen.queryByText(/Last week/)).toBeNull()
    expect(screen.queryByText(/on track/)).toBeNull()
    expect(screen.getByText('Numbers are counted from attendance.')).toBeInTheDocument()
  })

  it('offline: the saved week with its time', async () => {
    await saveSnapshot(`week:${teacher.classId}:${today}`, week())
    setup(() => 'offline')
    renderApp('/week')

    expect(await screen.findByText(/No network\. Showing the saved week \(today .+\)\./)).toBeInTheDocument()
    expect(screen.getByText('10 of 12')).toBeInTheDocument()
  })

  it('a past week: that week’s numbers and what she chose, with no buttons to change it (T-170)', async () => {
    const past = { ...week(), decision: 'recap' as const }
    const calls = setup(() => week(), {
      [`GET /api/classes/${teacher.classId}/ledger`]: () => ({ status: 200, body: ledger({ firstWeekOf: '2026-10-12' }) }),
      [`GET /api/classes/${teacher.classId}/ledger?week=2026-10-19`]: () => ({ status: 200, body: ledger({ firstWeekOf: '2026-10-12' }) }),
      [`GET /api/classes/${teacher.classId}/week/2026-10-19`]: () => ({ status: 200, body: past }),
    })
    renderApp('/week?week=2026-10-19')

    expect(await screen.findByRole('heading', { level: 1, name: 'Past week' })).toBeInTheDocument()
    expect(await screen.findByText('absent children were back within 2 school days. The week before: 9 of 13.')).toBeInTheDocument()
    expect(screen.getByRole('columnheader', { name: 'that week' })).toBeInTheDocument()
    expect(screen.getByText(/^6 of 36 children missed .*\.$/)).toBeInTheDocument()
    expect(screen.getByText('You planned a recap.')).toBeInTheDocument()
    for (const name of ['Plan recap', 'Not this week', 'Change']) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
    }
    expect(screen.queryByText(/this week/i, { selector: 'p, h1, h2, th' })).not.toBeInTheDocument()
    expect(calls.every((c) => c.key.startsWith('GET '))).toBe(true)
  })
})
