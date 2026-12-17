import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n } from '../../i18n'
import { db } from '../../offline/db'
import { fakeApi, renderApp, teacher, type FakeRoute } from '../../test/renderApp'
import { setSchoolDate } from './schoolDate'
import { istToday } from './schoolTime'
import type { AttendanceDay } from './types'

const i18n = initI18n()
const date = istToday()
const dayUrl = `GET /api/classes/${teacher.classId}/attendance/${date}`
const saveUrl = `POST /api/classes/${teacher.classId}/attendance`

const children = ['Ananya', 'Bhavana', 'Chetan', 'Ravi', 'Darshan', 'Deepa'].map((firstName, i) => ({
  id: `child-${i + 1}`,
  rollNo: i + 1,
  firstName,
}))

function day(overrides: Partial<AttendanceDay> = {}): AttendanceDay {
  return {
    date,
    status: 'sats',
    receivedAt: `${date}T09:00:00+05:30`,
    corrected: false,
    satsDiffers: false,
    syncAt: null,
    retryAt: null,
    absentChildIds: ['child-3', 'child-4'],
    children,
    ...overrides,
  }
}

function today(attendance: AttendanceDay | FakeRoute, extra: Record<string, FakeRoute> = {}) {
  return fakeApi({
    'GET /api/me': () => ({ status: 200, body: teacher }),
    [dayUrl]: typeof attendance === 'function' ? attendance : () => ({ status: 200, body: attendance }),
    ...extra,
  })
}

describe('TodayScreen', () => {
  beforeEach(async () => {
    localStorage.clear()
    await Promise.all([db.outbox.clear(), db.failed.clear(), db.snapshots.clear()])
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('in the demo class, works on the day she chose to act as (T-134)', async () => {
    const wednesday = new Date(`${date}T12:00:00+05:30`)
    wednesday.setUTCDate(wednesday.getUTCDate() - 4)
    const past = istToday(wednesday)
    setSchoolDate(past)
    const calls = today(day(), {
      'GET /api/me': () => ({ status: 200, body: { ...teacher, demo: { sampleVoiceNote: false, schoolDate: true } } }),
      [`GET /api/classes/${teacher.classId}/attendance/${past}`]: () => ({ status: 200, body: day({ date: past }) }),
    })
    renderApp('/')

    expect(await screen.findByRole('button', { name: 'Previous day' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 1 })).toContainElement(screen.getByRole('button', { name: 'Previous day' }))
    await waitFor(() => expect(calls.map((c) => c.key)).toContain(`GET /api/classes/${teacher.classId}/attendance/${past}`))
    expect(calls.map((c) => c.key)).not.toContain(dayUrl)
    expect(calls.find((c) => c.key.includes(`/attendance/${past}`))?.headers['X-School-Date']).toBe(past)
    setSchoolDate(null)
  })

  it('forgets a chosen day once the admin switch is off, and works on the real day (T-134)', async () => {
    const earlier = new Date(`${date}T12:00:00+05:30`)
    earlier.setUTCDate(earlier.getUTCDate() - 4)
    setSchoolDate(istToday(earlier))
    const calls = today(day(), {
      'GET /api/me': () => ({ status: 200, body: { ...teacher, demo: { sampleVoiceNote: false, schoolDate: false } } }),
    })
    renderApp('/')

    await waitFor(() => expect(calls.map((c) => c.key)).toContain(dayUrl))
    expect(calls.some((c) => c.key.includes(`/attendance/${istToday(earlier)}`))).toBe(false)
    expect(screen.queryByRole('button', { name: 'Previous day' })).not.toBeInTheDocument()
    await waitFor(() => expect(localStorage.getItem('slate.schoolDate')).toBeNull())
  })

  it('on a holiday says so and asks for nothing, unless her class has school (T-163)', async () => {
    const lessonUrl = `GET /api/classes/${teacher.classId}/lessons/${date}`
    const holiday = { status: 'noSchool' as const, receivedAt: null, absentChildIds: [], holiday: { name: 'Dasara', to: '2099-10-24' } }
    today(day(holiday), { [lessonUrl]: () => ({ status: 200, body: { date, lesson: null, nextInBook: null } }) })
    renderApp('/')

    expect(await screen.findByRole('heading', { name: 'Holiday: Dasara' })).toBeInTheDocument()
    expect(screen.getByText(/The last day is Saturday, October 24/)).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: /Today’s lesson/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('list', { name: 'Today’s steps' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Record today’s lesson' })).not.toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'My class has school today' }))
    expect(screen.getByText('Mark attendance here')).toBeInTheDocument()
  })

  it('offers "Record your greeting" until she has one, linking to the greeting step', async () => {
    today(day())
    renderApp('/')

    const card = await screen.findByRole('region', { name: 'Record your greeting' })

    expect(within(card).getByRole('link', { name: 'Record' })).toHaveAttribute('href', '/setup/greeting')
  })

  it('does not ask again after she withdrew her voice consent (T-172)', async () => {
    today(day(), { 'GET /api/me': () => ({ status: 200, body: { ...teacher, greeting: null, voiceWithdrawn: true } }) })
    renderApp('/')

    await screen.findByRole('heading', { level: 1, name: /^Today, / })

    expect(screen.queryByRole('region', { name: 'Record your greeting' })).not.toBeInTheDocument()
  })

  it('does not offer it once her greeting is recorded', async () => {
    today(day(), { 'GET /api/me': () => ({ status: 200, body: { ...teacher, greeting: { url: '/api/audio/abc', seconds: 8 } } }) })
    renderApp('/')

    await screen.findByRole('heading', { level: 1, name: /^Today, / })

    expect(screen.queryByRole('region', { name: 'Record your greeting' })).not.toBeInTheDocument()
  })

  it('has no gear in the title row: Settings is in the header\'s profile menu (T-109)', async () => {
    today(day())
    renderApp('/')

    await screen.findByRole('heading', { level: 1, name: /^Today, / })

    expect(screen.queryByRole('link', { name: 'Settings' })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Profile and settings' }))
    expect(screen.getByRole('menuitem', { name: 'Settings' })).toHaveAttribute('href', '/settings')
  })


  it('shows the SATS register with its source and time, and nothing waiting to send', async () => {
    today(day())
    renderApp('/')

    const card = await screen.findByRole('region', { name: /Attendance · SATS \(simulated\), 9:00/i })
    expect(within(card).getByText('2 absent')).toBeInTheDocument()
    expect(within(card).getByText('Chetan')).toBeInTheDocument()
    expect(within(card).getByText('Ravi')).toBeInTheDocument()
    expect(screen.getByText('Saved')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Record' })).toHaveAttribute('aria-pressed', 'false')
  })

  it('offers the sample voice note only to the demo teacher, and sends it like a recording (T-93)', async () => {
    const user = userEvent.setup()
    const audioUrl = `POST /api/classes/${teacher.classId}/lessons/${date}/audio`
    const calls = today(day(), {
      'GET /api/me': () => ({ status: 200, body: { ...teacher, demo: { sampleVoiceNote: true } } }),
      'GET /api/demo/voice-note': () => ({ status: 200, body: 'webm' }),
      [audioUrl]: () => ({ status: 202, body: { date, lesson: null, nextInBook: null } }),
    })
    renderApp('/')

    await user.click(await screen.findByRole('button', { name: 'Use the sample voice note (demo)' }))

    await waitFor(() => expect(calls.map((c) => c.key)).toContain(audioUrl))
  })

  it('has no sample voice note outside the demo', async () => {
    today(day())
    renderApp('/')

    await screen.findByRole('button', { name: 'Record' })

    expect(screen.queryByRole('button', { name: /sample voice note/ })).not.toBeInTheDocument()
  })

  it('says so when the sample voice note cannot be loaded', async () => {
    const user = userEvent.setup()
    today(day(), {
      'GET /api/me': () => ({ status: 200, body: { ...teacher, demo: { sampleVoiceNote: true } } }),
    })
    renderApp('/')

    await user.click(await screen.findByRole('button', { name: 'Use the sample voice note (demo)' }))

    expect(await screen.findByText('Could not load the sample voice note. Record one instead.')).toBeInTheDocument()
  })

  it('a correction edits a draft, saves through the outbox and shows "corrected by you"', async () => {
    let saved: unknown
    let server = day()
    today(() => ({ status: 200, body: server }), {
      [saveUrl]: ({ body }) => {
        saved = body
        server = day({ corrected: true, absentChildIds: ['child-3'] })
        return { status: 200, body: { date, present: 5, absent: 1 } }
      },
    })
    renderApp('/')

    await userEvent.click(await screen.findByRole('button', { name: 'Wrong? Correct it' }))
    expect(screen.getByRole('heading', { name: 'Correct attendance' })).toHaveFocus()
    expect(screen.getByText('2 absent · 4 present')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('checkbox', { name: '4 Ravi, absent' }))
    expect(screen.getByText('1 absent · 5 present')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('region', { name: /corrected by you/ })).toBeInTheDocument()
    await waitFor(() => expect(saved).toMatchObject({ date, absentChildIds: ['child-3'] }))
    await waitFor(() => expect(screen.getByText('Saved')).toBeInTheDocument())
    await waitFor(() => expect(screen.getByTestId('announcer')).toHaveTextContent('Attendance saved'))
  })

  it('Cancel discards the draft and sends nothing', async () => {
    const calls = today(day())
    renderApp('/')

    await userEvent.click(await screen.findByRole('button', { name: 'Wrong? Correct it' }))
    await userEvent.click(screen.getByRole('checkbox', { name: '1 Ananya, present' }))
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))

    expect(await screen.findByText('2 absent')).toBeInTheDocument()
    expect(calls.some((c) => c.key === saveUrl)).toBe(false)
    await waitFor(() => expect(screen.getByTestId('announcer')).toHaveTextContent('Changes discarded'))
  })

  it('SATS not in yet: names the sync and retry times, and she can mark it here with everyone present', async () => {
    today(day({ status: 'waiting', receivedAt: null, syncAt: '09:00:00', retryAt: '14:00:00', absentChildIds: [] }))
    renderApp('/')

    expect(await screen.findByText('SATS attendance has not come in yet')).toBeInTheDocument()
    expect(screen.getByText(/It comes in at 9:00.*If it is late, we check again at 2:00/)).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Mark it here if you prefer' }))

    expect(screen.getByRole('heading', { name: 'Mark attendance here' })).toBeInTheDocument()
    expect(screen.getByText('0 absent · 6 present')).toBeInTheDocument()
  })

  it('her own marking, with a later SATS register that differs', async () => {
    today(day({ status: 'manual', satsDiffers: true }))
    renderApp('/')

    expect(await screen.findByRole('region', { name: 'Attendance · marked by you' })).toBeInTheDocument()
    expect(screen.getByText(/SATS attendance came in at 9:00.*We kept your marking\./)).toBeInTheDocument()
  })

  it('says so when nobody is absent', async () => {
    today(day({ absentChildIds: [] }))
    renderApp('/')

    expect(await screen.findByText('Everyone is here today.')).toBeInTheDocument()
  })

  it('still missing after the 2 pm retry: asks her to mark it so tonight’s messages can go', async () => {
    today(day({ status: 'missing', receivedAt: null, absentChildIds: [] }))
    renderApp('/')

    expect(await screen.findByText('Still missing after 2 pm')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: /Attendance didn’t come in today/ })).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Mark attendance' }))

    expect(screen.getByRole('heading', { name: 'Mark attendance here' })).toBeInTheDocument()
  })

  it('offline: the correction waits in the outbox and is sent once when the network is back', async () => {
    let online = false
    const calls = today(day(), {
      [saveUrl]: () => (online ? { status: 200, body: { date, present: 3, absent: 3 } } : 'offline'),
    })
    renderApp('/')

    await userEvent.click(await screen.findByRole('button', { name: 'Wrong? Correct it' }))
    await userEvent.click(screen.getByRole('checkbox', { name: '1 Ananya, present' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByText('1 waiting to send')).toBeInTheDocument()
    expect(screen.getByText('3 absent')).toBeInTheDocument()

    online = true
    await act(async () => {
      window.dispatchEvent(new Event('online'))
    })

    expect(await screen.findByText('Saved')).toBeInTheDocument()
    const posts = calls.filter((c) => c.key === saveUrl)
    expect(posts).toHaveLength(2)
    expect(posts[0]?.body).toEqual(posts[1]?.body)
  })

  it('offline on open: shows the last register it saw', async () => {
    let offline = false
    today(() => (offline ? 'offline' : { status: 200, body: day() }))
    const first = renderApp('/')
    expect(await screen.findByText('2 absent')).toBeInTheDocument()
    first.unmount()

    offline = true
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    renderApp('/')

    expect(await screen.findByText('2 absent')).toBeInTheDocument()
    expect(screen.getByText(/^No network\. Showing what was saved at .+\. It updates when the network returns\.$/)).toBeInTheDocument()
    vi.restoreAllMocks()
  })

  it('bottom nav marks Today and opens the other tabs', async () => {
    today(day())
    renderApp('/')

    const nav = await screen.findByRole('navigation', { name: 'Main' })
    expect(within(nav).getByRole('link', { name: 'Today' })).toHaveAttribute('aria-current', 'page')
    // Five tabs again (D-117, T-129).
    expect(within(nav).getAllByRole('link').map((link) => link.textContent)).toEqual(['Today', 'Approve', 'Missed', 'Back today', 'Week'])
    expect(within(nav).getByRole('link', { name: 'Missed' })).toHaveAttribute('href', '/missed')
    expect(within(nav).getByRole('link', { name: 'Back today' })).toHaveAttribute('href', '/back')

    // Every tab is a real screen now (Week, T6, was the last placeholder until T-46).
    await userEvent.click(within(nav).getByRole('link', { name: 'Week' }))

    expect(screen.getByRole('heading', { level: 1, name: 'This week' })).toHaveFocus()
    expect(within(nav).getByRole('link', { name: 'Week' })).toHaveAttribute('aria-current', 'page')
  })

  it('reminds her of a recap she planned last week, and says nothing when she skipped', async () => {
    const lastWeek = (decision: 'recap' | 'skip') => () => ({
      status: 200,
      body: {
        from: '2026-10-12',
        to: '2026-10-17',
        empty: false,
        thisWeek: { from: '2026-10-12', to: '2026-10-17', oneDay: 6, twoDays: 0, threeDays: 0, fourPlusDays: 0, backWithinTwoDays: 6, total: 6 },
        lastWeek: { from: '2026-10-05', to: '2026-10-10', oneDay: 0, twoDays: 0, threeDays: 0, fourPlusDays: 0, backWithinTwoDays: 0, total: 0 },
        reasons: { unwell: 0, travelOrWork: 0, festival: 0, neededAtHome: 0, other: 0, notGiven: 6 },
        nudge: { lessonId: 'l1', date: '2026-10-13', competencyIds: ['M3.SUB.BORROW'], n: 6, total: 36, minutes: 10, nextCompetencyId: null },
        decision,
      },
    })
    const weekUrl = (d: string) => {
      const monday = new Date(`${d}T00:00:00Z`)
      monday.setUTCDate(monday.getUTCDate() - 7)
      return `GET /api/classes/${teacher.classId}/week/${monday.toISOString().slice(0, 10)}`
    }
    today(day(), { [weekUrl(date)]: lastWeek('recap') })
    const { unmount } = renderApp('/')

    const card = await screen.findByRole('region', { name: 'Recap planned this week' })
    expect(card).toHaveTextContent('M3.SUB.BORROW: 10 minutes this week.') // names come from the curriculum (not loaded here)
    unmount()

    vi.unstubAllGlobals()
    today(day(), { [weekUrl(date)]: lastWeek('skip') })
    renderApp('/')
    await screen.findByText('2 absent')
    expect(screen.queryByRole('region', { name: 'Recap planned this week' })).toBeNull()
  })
})
