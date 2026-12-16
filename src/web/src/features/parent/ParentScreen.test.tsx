import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n, LANGUAGE_STORAGE_KEY } from '../../i18n'
import { fakeApi, renderApp, type FakeRoute } from '../../test/renderApp'
import { listenLabelKey } from './listenLabel'
import { sticksText } from './sticksText'
import type { ParentCatchUp } from './types'

const i18n = initI18n()
const token = 'AbCdEfGhIjKlMnOpQrStUv'
const pageUrl = `GET /api/p/${token}`

function page(overrides: Partial<ParentCatchUp> = {}): ParentCatchUp {
  return {
    kind: 'catchUp',
    language: 'en',
    childName: 'Ravi',
    teacherName: 'Shobha',
    stopped: false,
    answered: false,
    choiceId: null,
    locked: false,
    expiresAt: '2026-11-06T13:30:00Z',
    homework: { book: 'textbook', part: 2, page: 15 },
    audio: {
      segments: [
        { kind: 'disclosure', url: `/api/p/${token}/audio/d`, seconds: 4 },
        { kind: 'script', url: `/api/p/${token}/audio/s`, seconds: 50 },
      ],
      totalSeconds: 54,
    },
    transcript: { disclosureText: 'This is a lesson from your child’s teacher.', script: 'Today we take away…', keyWordsKn: ['ಕಳೆ'] },
    activity: { question: '43 − 18', number: 43, instruction: 'Open one bundle. Now take away 18.', objectOption: 'No sticks? Use bottle caps.' },
    check: {
      question: '52 − 27',
      prompt: null,
      options: [
        { id: 0, number: 35 },
        { id: 1, number: 25 },
        { id: 2, number: 15 },
      ],
    },
    ...overrides,
  }
}

function setup(current: () => unknown, extra: Record<string, FakeRoute> = {}, status = () => 200) {
  return fakeApi({ [pageUrl]: () => ({ status: status(), body: current() }), ...extra })
}

describe('P3 / P1 rules', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
  })

  it.each([
    ['idle', 'Listen'],
    ['loading', 'Loading…'],
    ['playing', 'Pause'],
    ['paused', 'Resume'],
    ['ended', 'Listen again'],
  ] as const)('Listen button reads %s → %s', (state, label) => {
    expect(i18n.t(listenLabelKey(state))).toBe(label)
  })

  it.each([
    [347, '3 bundles of a hundred, 4 bundles of ten, 7 loose sticks'],
    [43, '4 bundles of ten, 3 loose sticks'],
    [110, '1 bundle of a hundred, 1 bundle of ten'],
    [1, '1 loose stick'],
    [0, 'No sticks'],
  ])('sticks for %d read "%s"', (n, text) => {
    expect(sticksText(i18n.t, n)).toBe(text)
  })
})

describe('ParentScreen', () => {
  beforeEach(async () => {
    localStorage.clear()
    await i18n.changeLanguage('en')
    localStorage.clear()
    vi.spyOn(HTMLMediaElement.prototype, 'play').mockResolvedValue()
    vi.spyOn(HTMLMediaElement.prototype, 'pause').mockReturnValue()
  })

  afterEach(() => {
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
  })

  it('opens in the family’s language without changing the language saved on the phone', async () => {
    setup(() => page({ language: 'te' }))
    renderApp(`/p/${token}`)

    expect(await screen.findByRole('heading', { level: 1, name: 'Ravi కోసం పాఠం' })).toHaveFocus()
    expect(document.documentElement.lang).toBe('te')
    expect(screen.getByText('AI సహాయంతో · Shobha టీచర్ ఆమోదించారు')).toBeInTheDocument()
    expect(localStorage.getItem(LANGUAGE_STORAGE_KEY)).toBeNull()
    expect(i18n.language).toBe('en')
  })

  it('a link from the approved templates, with a stray {{1}} before the token, opens the page (T-104)', async () => {
    const calls = setup(() => page({ language: 'te' }))
    renderApp(`/p/%7B%7B1%7D%7D${token}`)

    expect(await screen.findByRole('heading', { level: 1, name: 'Ravi కోసం పాఠం' })).toBeInTheDocument()
    expect(calls.map((c) => c.key)).toContain(pageUrl)
    expect(calls.every((c) => !c.key.includes('{{') && !c.key.includes('%7B'))).toBe(true)
  })

  it('P1: Listen shows feedback at once, the parts are labelled, and Next works without playing', async () => {
    setup(() => page())
    renderApp(`/p/${token}`)

    expect(await screen.findByText('Step 1 of 4')).toBeInTheDocument()
    expect(screen.getByRole('list', { name: 'Parts of the lesson' })).toHaveTextContent('Computer voice· Lesson')
    expect(screen.getByText('0:54')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Listen' }))
    expect(screen.getByRole('button', { name: 'Loading…' })).toBeInTheDocument()
    expect(HTMLMediaElement.prototype.play).toHaveBeenCalled()

    await userEvent.click(screen.getByText('Read the words'))
    expect(screen.getByText('Today we take away…')).toHaveAttribute('lang', 'en')
    expect(screen.getByText('ಕಳೆ')).toHaveAttribute('lang', 'kn')

    await userEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Activity at home' })).toHaveFocus()
  })

  it('P2: the sticks picture has its words, then the homework page', async () => {
    setup(() => page())
    renderApp(`/p/${token}?step=2`)

    expect(await screen.findByText('4 bundles of ten, 3 loose sticks')).toBeInTheDocument()
    expect(screen.getByText('Open one bundle. Now take away 18.')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Homework: page 15' })).toBeInTheDocument()
    expect(screen.getByText('Textbook Part 2 · show Shobha teacher when you come back.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Next: question' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Question' })).toBeInTheDocument()
  })

  it('her note on Listen and the lesson video on the activity page, as she approved them (T-103)', async () => {
    setup(() => page({ note: 'We wrote numbers on leaves.', videoUrl: 'https://diksha.gov.in/play/content/do_1' }))
    renderApp(`/p/${token}`)

    expect(await screen.findByText('We wrote numbers on leaves.')).toBeInTheDocument()
    expect(screen.getByText('A note from Shobha')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByRole('link', { name: 'Watch the video' })).toHaveAttribute('href', 'https://diksha.gov.in/play/content/do_1')
  })

  it('no note and no video: neither shows', async () => {
    setup(() => page())
    renderApp(`/p/${token}?step=2`)

    expect(await screen.findByText('Open one bundle. Now take away 18.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Watch the video' })).not.toBeInTheDocument()
    expect(screen.queryByText(/A note from/)).not.toBeInTheDocument()
  })

  it('P3: no numeral before the tap; the chosen one is sent, shown back with Try again and Next, then Well done', async () => {
    let current = page()
    const calls = setup(() => current, {
      [`POST /api/p/${token}/answer`]: () => {
        current = { ...current, answered: true, choiceId: 1 }
        return { status: 200, body: { attempt: 1, locked: false } }
      },
    })
    renderApp(`/p/${token}?step=3`)

    const answers = await screen.findByRole('list', { name: 'Answers' })
    expect(screen.getByText('52 − 27 = ?')).toBeInTheDocument()
    expect(screen.getByText('Ravi, tap the right picture')).toBeInTheDocument()
    expect(within(answers).queryByText('35')).toBeNull()
    expect(within(answers).queryByText('25')).toBeNull()
    expect(screen.getByText('Tap one picture')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: '3 bundles of ten, 5 loose sticks' }))
    await userEvent.click(screen.getByRole('button', { name: '2 bundles of ten, 5 loose sticks' }))
    const chosen = screen.getByRole('button', { name: '2 bundles of ten, 5 loose sticks, 25' })
    expect(chosen).toHaveAttribute('aria-pressed', 'true')
    expect(within(answers).getByText('25')).toBeInTheDocument()
    expect(within(answers).queryByText('35')).toBeNull()

    await userEvent.click(screen.getByRole('button', { name: 'This one, send' }))

    // D-108: their choice comes back with one more try; nothing says right or wrong.
    expect(await screen.findByText('Your answer')).toBeInTheDocument()
    expect(screen.getByText('25')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument()
    expect(screen.queryByText(/correct|wrong|right answer/i)).toBeNull()
    await userEvent.click(screen.getByRole('button', { name: 'Next' }))

    expect(await screen.findByText('Well done, Ravi')).toBeInTheDocument()
    expect(screen.getByText('Shobha teacher will see this.')).toBeInTheDocument()
    expect(screen.getByText('Bring page 15 to school.')).toBeInTheDocument()
    // One star line (D-81) with the child's name from the page's own text and no number.
    const star = screen.getByText('Ravi earned a star for doing this catch-up.')
    expect(star.textContent).not.toMatch(/\d/)
    const answer = calls.find((c) => c.key === `POST /api/p/${token}/answer`)
    expect(answer?.body).toMatchObject({ choiceId: 1 })
    expect(screen.queryByText(/correct|wrong|right answer/i)).toBeNull()
  })

  it('P3: a failed send keeps the choice and Try again reuses the same request ID', async () => {
    let online = false
    const calls = setup(() => page(), {
      [`POST /api/p/${token}/answer`]: () => (online ? { status: 200, body: { attempt: 1, locked: false } } : 'offline'),
    })
    renderApp(`/p/${token}?step=3`)

    await userEvent.click(await screen.findByRole('button', { name: '1 bundle of ten, 5 loose sticks' }))
    await userEvent.click(screen.getByRole('button', { name: 'This one, send' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not send. Your choice is still here.')
    expect(screen.getByRole('button', { name: '1 bundle of ten, 5 loose sticks, 15' })).toHaveAttribute('aria-pressed', 'true')
    online = true
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByText('Your answer')).toBeInTheDocument()
    const sends = calls.filter((c) => c.key === `POST /api/p/${token}/answer`)
    const ids = sends.map((send) => (send.body as { clientRequestId: string }).clientRequestId)
    expect(ids).toHaveLength(2)
    expect(new Set(ids).size).toBe(1)
  })

  it('reopened: starts at Listen; the answer page shows their choice, with Try again until both tries are used (T-116)', async () => {
    setup(() => page({ answered: true, choiceId: 1 }))
    const { unmount } = renderApp(`/p/${token}`)
    expect(await screen.findByRole('heading', { level: 1, name: 'Ravi’s lesson' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Back' })).toBeNull()
    expect(screen.getByText('Message from Shobha teacher')).toBeInTheDocument()
    unmount()

    renderApp(`/p/${token}?step=3`)
    expect(await screen.findByText('Your answer')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument()
    expect(screen.queryByRole('list', { name: 'Answers' })).toBeNull()
  })

  it('Done: “Was this helpful?” sends one tap, a second tap changes it, and it is optional (T-182)', async () => {
    const sent: { helpful: boolean; clientRequestId: string }[] = []
    let failing = true
    setup(() => page({ answered: true, choiceId: 1 }), {
      [`POST /api/p/${token}/helpful`]: ({ body }) => {
        const request = body as { helpful: boolean; clientRequestId: string }
        sent.push(request)
        return failing ? 'offline' : { status: 200, body: { helpful: request.helpful } }
      },
    })
    renderApp(`/p/${token}?step=4`)

    const question = await screen.findByRole('group', { name: 'Was this helpful?' })
    const yes = within(question).getByRole('button', { name: 'Yes' })
    const no = within(question).getByRole('button', { name: 'No' })
    expect([yes, no].map((b) => b.getAttribute('aria-pressed'))).toEqual(['false', 'false'])
    await userEvent.click(yes)
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not send. Check the network and tap again.')
    expect(yes).toHaveAttribute('aria-pressed', 'false')

    failing = false
    await userEvent.click(yes)
    expect(await within(question).findByText('Thank you for telling us.')).toBeInTheDocument()
    expect(yes).toHaveAttribute('aria-pressed', 'true')
    await userEvent.click(no)
    await waitFor(() => expect(no).toHaveAttribute('aria-pressed', 'true'))

    // The retry is the same request; the change of mind is a new one.
    expect(sent.map((s) => s.helpful)).toEqual([true, true, false])
    expect(sent[1]?.clientRequestId).toBe(sent[0]?.clientRequestId)
    expect(sent[2]?.clientRequestId).not.toBe(sent[0]?.clientRequestId)
    expect(screen.getByRole('button', { name: 'Finish' })).toBeEnabled()
  })

  it('Back from Done opens the answer page, locked once both tries are used (T-116)', async () => {
    setup(() => page({ answered: true, choiceId: 1, locked: true }))
    renderApp(`/p/${token}?step=4`)

    await userEvent.click(await screen.findByRole('button', { name: 'Back' }))

    expect(await screen.findByText('Your answer')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Try again' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Next' })).toBeInTheDocument()
  })

  it('stop: one confirmation, then Messages stopped; Start them again brings the lesson back', async () => {
    let current = page()
    const calls = setup(() => current, {
      [`POST /api/p/${token}/stop`]: () => {
        current = { ...page(), stopped: true, audio: null, transcript: null, activity: null, check: null }
        return { status: 200, body: { stopped: true } }
      },
      [`POST /api/p/${token}/restart`]: () => {
        current = page()
        return { status: 200, body: { stopped: false } }
      },
    })
    renderApp(`/p/${token}`)

    await userEvent.click(await screen.findByRole('button', { name: 'Stop these messages' }))
    const dialog = screen.getByRole('dialog', { name: 'Stop messages for Ravi?' })
    expect(within(dialog).getByRole('button', { name: 'No, keep them coming' })).toHaveFocus()
    expect(dialog).toHaveTextContent('You can start them again any time.')

    await userEvent.click(within(dialog).getByRole('button', { name: 'Stop messages' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Messages stopped' })).toBeInTheDocument()
    expect(screen.getByText('When Ravi comes back, the teacher will help as usual.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Stop these messages' })).toBeNull()
    expect(screen.queryByText('Step 1 of 4')).toBeNull()

    await userEvent.click(screen.getByRole('button', { name: 'Start them again' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Ravi’s lesson' })).toBeInTheDocument()
    expect(calls.map((c) => c.key)).toEqual(
      expect.arrayContaining([`POST /api/p/${token}/stop`, `POST /api/p/${token}/restart`]),
    )
  })

  it('stop dialog closes with “No, keep them coming” and nothing is sent', async () => {
    const calls = setup(() => page())
    renderApp(`/p/${token}`)

    await userEvent.click(await screen.findByRole('button', { name: 'Stop these messages' }))
    await userEvent.click(screen.getByRole('button', { name: 'No, keep them coming' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(calls.some((c) => c.key.endsWith('/stop'))).toBe(false)
  })

  it('an old link says so, still shows the homework and keeps the stop link', async () => {
    setup(
      () => ({ kind: 'catchUp', language: 'en', childName: 'Ravi', teacherName: 'Shobha', homework: { book: 'textbook', part: 2, page: 15 } }),
      {},
      () => 410,
    )
    renderApp(`/p/${token}`)

    expect(await screen.findByRole('heading', { level: 1, name: 'This link is old' })).toBeInTheDocument()
    expect(screen.getByText('Shobha teacher will send a new one. You don’t need to do anything.')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Homework: page 15' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Stop these messages' })).toBeInTheDocument()
  })

  it('an unknown link says it doesn’t work', async () => {
    fakeApi({})
    renderApp(`/p/${token}`)

    expect(await screen.findByText('This link doesn’t work. Ask the teacher to send it again.')).toBeInTheDocument()
  })

  it('no network on open: says nothing was lost and offers Try again', async () => {
    let online = false
    fakeApi({ [pageUrl]: () => (online ? { status: 200, body: page() } : 'offline') })
    renderApp(`/p/${token}`)

    expect(await screen.findByText(/No network\. Nothing was lost\./)).toBeInTheDocument()
    online = true
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Ravi’s lesson' })).toBeInTheDocument()
  })

  it('P3: the sum shows once, as code wrote it, not again in the AI sentence (T-187)', async () => {
    const check = { question: '103 + 463', prompt: 'Which picture shows 103 + 463?', options: [{ id: 0, number: 35 }, { id: 1, number: 25 }] }
    setup(() => page({ check }))
    renderApp(`/p/${token}?step=3`)

    expect(await screen.findByText('103 + 463 = ?')).toBeInTheDocument()
    expect(screen.getAllByText(/103 \+ 463/)).toHaveLength(1)
    expect(screen.getByText('Ravi, tap the right picture')).toBeInTheDocument()
  })

  it('P3: a question that is only numbers keeps the sentence that says what is asked (T-187)', async () => {
    const check = { question: '246 · 642 · 624', prompt: 'Which picture shows the biggest number?', options: [{ id: 0, number: 35 }, { id: 1, number: 25 }] }
    setup(() => page({ check }))
    renderApp(`/p/${token}?step=3`)

    expect(await screen.findByText('Which picture shows the biggest number?')).toBeInTheDocument()
    expect(screen.getByText('246 · 642 · 624')).toBeInTheDocument()
  })
})
