import { act, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n } from '../../i18n'
import { db } from '../../offline/db'
import { fakeApi, renderApp, type FakeRoute } from '../../test/renderApp'
import { clipUrl, forget, forgetExpired } from './kept'
import type { ParentCatchUp, ParentEvening } from './types'

const i18n = initI18n()
const token = 'KeptKeptKeptKeptKept22'
const clip = `/api/p/${token}/audio/s`
const inDays = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString()

const catchUp = (overrides: Partial<ParentCatchUp> = {}): ParentCatchUp => ({
  kind: 'catchUp', language: 'en', childName: 'Ravi', teacherName: 'Shobha', stopped: false, answered: false, choiceId: null,
  locked: false, expiresAt: inDays(14), homework: null,
  audio: { segments: [{ kind: 'script', url: clip, seconds: 50 }], totalSeconds: 50 },
  transcript: null,
  activity: { question: '43 − 18', number: 43, instruction: null, objectOption: null },
  check: { question: '52 − 27', prompt: null, options: [{ id: 0, number: 35 }, { id: 1, number: 25 }, { id: 2, number: 15 }] },
  ...overrides,
})

const evening: ParentEvening = {
  kind: 'evening', language: 'en', childName: 'Ravi', teacherName: 'Shobha', text: 'We missed Ravi today.', greeting: null,
  stopped: false, reason: null, expiresAt: inDays(14),
}

describe('a family page without data (T-179)', () => {
  let online: boolean
  let page: ParentCatchUp | ParentEvening
  let status: number
  const sent: { path: string; body: Record<string, unknown> }[] = []

  function post(path: string, answer: (body: Record<string, unknown>) => ReturnType<FakeRoute>): Record<string, FakeRoute> {
    return {
      [`POST /api/p/${token}/${path}`]: ({ body }) => {
        if (!online) {
          return 'offline'
        }
        sent.push({ path, body: body as Record<string, unknown> })
        return answer(body as Record<string, unknown>)
      },
    }
  }

  beforeEach(async () => {
    await i18n.changeLanguage('en')
    online = true
    status = 200
    page = catchUp()
    sent.length = 0
    URL.createObjectURL = vi.fn<() => string>(() => 'blob:kept')
    URL.revokeObjectURL = vi.fn<() => void>()
    await forget(token)
    fakeApi({
      [`GET /api/p/${token}`]: () => (online ? { status, body: page } : 'offline'),
      [`GET ${clip}`]: () => (online ? { status: 200, body: 'sound', headers: { 'Content-Type': 'audio/ogg' } } : 'offline'),
      ...post('answer', ({ choiceId }) => {
        if (page.kind === 'catchUp') {
          page = { ...page, locked: page.answered, answered: true, choiceId: choiceId as number }
          return { status: 200, body: { attempt: page.locked ? 2 : 1, locked: page.locked } }
        }
        return { status: 404 }
      }),
      ...post('reason', ({ category }) => ({ status: 200, body: { category } })),
    })
  })

  afterEach(async () => {
    vi.unstubAllGlobals()
    await forget(token)
  })

  /** Opens it with a network and waits until its clip is on the phone. */
  async function openOnce(path = '') {
    const { unmount } = renderApp(`/p/${token}${path}`)
    await waitFor(() => expect(clipUrl(clip)).toBe('blob:kept'))
    unmount()
  }

  const choose = async (name: string) => {
    await userEvent.click(await screen.findByRole('button', { name }))
    await userEvent.click(screen.getByRole('button', { name: 'This one, send' }))
  }
  /** The line on the page. The screen-reader announcement has the same words, comes 50 ms later and stays. */
  const waitingLine = { selector: 'output span' }
  const backOnline = async () => {
    online = true
    await act(async () => void window.dispatchEvent(new Event('online')))
  }

  it('opened once, the page and its clip work without a network', async () => {
    await openOnce()
    online = false
    const played: string[] = []
    vi.stubGlobal('Audio', class {
      constructor(url: string) {
        played.push(url)
      }
      play = () => Promise.resolve()
      pause = () => {}
    })
    renderApp(`/p/${token}`)

    expect(await screen.findByRole('heading', { level: 1, name: 'Ravi’s lesson' })).toBeInTheDocument()
    expect(screen.getByText('No network. This page is saved on your phone.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Listen' }))
    expect(played).toEqual(['blob:kept'])

    await backOnline()
    await waitFor(() => expect(screen.queryByText(/saved on your phone/)).not.toBeInTheDocument())
  })

  it('answers made without a network wait, also when the page is opened again, and go once and in order', async () => {
    await openOnce()
    online = false
    const first = renderApp(`/p/${token}?step=3`)
    await choose('3 bundles of ten, 5 loose sticks')
    expect(await screen.findByText('Your answer')).toBeInTheDocument()
    expect(await screen.findByText(/^Waiting to send\./, waitingLine)).toBeInTheDocument()
    first.unmount()

    renderApp(`/p/${token}?step=3`)
    await userEvent.click(await screen.findByRole('button', { name: 'Try again' }))
    await choose('2 bundles of ten, 5 loose sticks')
    expect(await screen.findByText('Your answer')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Try again' })).not.toBeInTheDocument() // both tries used (D-108)
    expect(sent).toEqual([])

    await backOnline()
    await waitFor(() => expect(screen.queryByText(/^Waiting to send\./, waitingLine)).not.toBeInTheDocument())
    await backOnline()
    expect(sent.map((s) => s.body.choiceId)).toEqual([0, 1])
    expect(new Set(sent.map((s) => s.body.clientRequestId)).size).toBe(2)
    expect(await db.familyTaps.count()).toBe(0)
  })

  it('a reason changed while waiting goes once, as last chosen', async () => {
    page = evening
    const online1 = renderApp(`/p/${token}`)
    await screen.findByText('We missed Ravi today.')
    online = false
    for (const [open, reason] of [[/Is everything OK/, 'Unwell'], ['Change', 'Other']] as const) {
      await userEvent.click(await screen.findByRole('button', { name: open }))
      await userEvent.click(screen.getByRole('button', { name: reason }))
      await userEvent.click(screen.getByRole('button', { name: 'Send' }))
      await userEvent.click(await screen.findByRole('button', { name: 'OK' }))
    }
    await backOnline()
    await waitFor(() => expect(sent.map((s) => s.body.category)).toEqual(['other']))
    online1.unmount()
  })

  it('an answer the server refuses for good is dropped, and the page shows what the server has', async () => {
    await openOnce()
    online = false
    renderApp(`/p/${token}?step=3`)
    await choose('3 bundles of ten, 5 loose sticks')
    await screen.findByText(/^Waiting to send\./, waitingLine)
    page = catchUp({ answered: true, locked: true, choiceId: 2 }) // both tries used on the family's other phone
    fakeApi({ [`GET /api/p/${token}`]: () => ({ status: 200, body: page }), [`POST /api/p/${token}/answer`]: () => ({ status: 409 }) })
    await backOnline()

    await waitFor(async () => expect(await db.familyTaps.count()).toBe(0))
    expect(await screen.findByText('15')).toBeInTheDocument()
  })

  it.each([
    ['expired', () => { status = 410 }],
    ['gone', () => { status = 404 }],
    ['stopped', () => { page = catchUp({ stopped: true, audio: null, activity: null, check: null }) }],
  ])('nothing stays on the phone once the link is %s', async (_, change) => {
    await openOnce()
    expect(await db.familyPages.get(token)).toBeDefined()
    change()
    renderApp(`/p/${token}`)

    await waitFor(async () => expect(await db.familyPages.get(token)).toBeUndefined())
    expect(await db.familyClips.where('token').equals(token).count()).toBe(0)
    expect(clipUrl(clip)).toBe(clip)
  })

  it('an expired page doesn’t open without a network and is removed when the app opens', async () => {
    await openOnce()
    await db.familyPages.update(token, { expiresAt: Date.now() - 1 })
    online = false
    renderApp(`/p/${token}`)
    expect(await screen.findByText(/No network\. Nothing was lost\./)).toBeInTheDocument()

    expect(await db.familyPages.get(token)).toBeUndefined()
    await forgetExpired()
    expect(await db.familyClips.where('token').equals(token).count()).toBe(0)
  })
})
