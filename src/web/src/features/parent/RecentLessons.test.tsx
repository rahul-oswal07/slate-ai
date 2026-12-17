import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n } from '../../i18n'
import { fakeApi, renderApp } from '../../test/renderApp'
import type { ParentEvening, ParentWeeklyStar, RecentLesson } from './types'

const i18n = initI18n()
const token = 'ZyXwVuTsRqPoNmLkJiHgFe'
const starToken = 'StarStarStarStarStar22'

const evening: ParentEvening = {
  kind: 'evening', language: 'en', childName: 'Ravi', teacherName: 'Shobha', text: 'We missed Ravi today.',
  greeting: null, stopped: false, reason: null,
}
const star: ParentWeeklyStar = {
  kind: 'weeklyStar', language: 'en', childName: 'Ravi', teacherName: 'Shobha', weekOf: '2026-12-07', stopped: false,
  message: 'Ravi came every day.', badge: 'Ravi, star of the week',
}
const lessons: RecentLesson[] = [
  { kind: 'evening', date: '2026-12-16', token, done: null },
  { kind: 'catchUp', date: '2026-12-07', token: 'CatchCatchCatchCatch22', done: false },
  { kind: 'todays', date: '2026-12-10', token: 'TodayTodayTodayToday22', done: true },
  { kind: 'weeklyStar', date: '2026-12-07', token: starToken, done: null },
]

describe('Recent lessons (T-183)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('opens from a message, lists each lesson with done or not done, and a tap opens it', async () => {
    fakeApi({
      [`GET /api/p/${token}`]: () => ({ status: 200, body: evening }),
      [`GET /api/p/${starToken}`]: () => ({ status: 200, body: star }),
      [`GET /api/p/${token}/recent`]: () => ({ status: 200, body: { lessons } }),
    })
    renderApp(`/p/${token}`)

    await userEvent.click(await screen.findByRole('button', { name: 'Recent lessons' }))
    expect(screen.getByRole('heading', { level: 1, name: 'Recent lessons' })).toHaveFocus()
    const links = within(await screen.findByRole('list')).getAllByRole('link')
    expect(links.map((l) => l.textContent)).toEqual([
      'Evening message16 Dec',
      'Weekly catch-upWeek of 7 DecNot done yet',
      'Today’s lesson10 DecDone',
      'Star of the weekWeek of 7 Dec',
    ])
    expect(links.map((l) => l.getAttribute('aria-current'))).toEqual(['page', null, null, null])

    await userEvent.click(screen.getByRole('link', { name: /Star of the week/ }))
    expect(await screen.findByText('Ravi came every day.')).toBeInTheDocument()
  })

  it('Back returns to the step they were on', async () => {
    fakeApi({
      [`GET /api/p/${starToken}`]: () => ({ status: 200, body: star }),
      [`GET /api/p/${starToken}/recent`]: () => ({ status: 200, body: { lessons } }),
    })
    renderApp(`/p/${starToken}?step=badge`)

    await userEvent.click(await screen.findByRole('button', { name: 'Recent lessons' }))
    await userEvent.click(screen.getByRole('button', { name: 'Back' }))
    expect(await screen.findByText('Ravi, star of the week')).toBeInTheDocument()
  })

  it('says so when it can’t load, and has no way in once the family stopped messages', async () => {
    fakeApi({ [`GET /api/p/${token}`]: () => ({ status: 200, body: evening }), [`GET /api/p/${token}/recent`]: () => 'offline' })
    const { unmount } = renderApp(`/p/${token}?view=recent`)
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the lessons.')
    unmount()

    fakeApi({ [`GET /api/p/${token}`]: () => ({ status: 200, body: { ...evening, stopped: true } }) })
    renderApp(`/p/${token}?view=recent`)
    expect(await screen.findByRole('heading', { name: 'Messages stopped' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Recent lessons' })).not.toBeInTheDocument()
  })
})
