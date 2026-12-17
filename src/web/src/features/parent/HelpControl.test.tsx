import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n } from '../../i18n'
import { fakeApi, renderApp } from '../../test/renderApp'
import { forget } from './kept'
import type { ParentCatchUp, ParentEvening } from './types'

const i18n = initI18n()
const token = 'HelpHelpHelpHelpHelp22'
const expiresAt = new Date(Date.now() + 86_400_000).toISOString()

const catchUp: ParentCatchUp = {
  kind: 'catchUp', language: 'en', childName: 'Ravi', teacherName: 'Shobha', stopped: false, answered: true, choiceId: 0,
  locked: true, expiresAt, homework: null, audio: null, transcript: null,
  activity: { question: '43 − 18', number: 43, instruction: null, objectOption: null },
  check: { question: '52 − 27', prompt: null, options: [{ id: 0, number: 35 }, { id: 1, number: 25 }, { id: 2, number: 15 }] },
}
const evening: ParentEvening = {
  kind: 'evening', language: 'en', childName: 'Ravi', teacherName: 'Shobha', text: 'We missed Ravi today.', greeting: null,
  stopped: false, reason: null, expiresAt,
}

function setup(page: ParentCatchUp | ParentEvening, answer: () => 'ok' | 'offline' | 500 = () => 'ok') {
  return fakeApi({
    [`GET /api/p/${token}`]: () => ({ status: 200, body: page }),
    [`POST /api/p/${token}/help`]: ({ body }) => {
      const result = answer()
      return result === 'ok'
        ? { status: 200, body: { choice: (body as { choice: string }).choice } }
        : result === 'offline' ? 'offline' : { status: result }
    },
  })
}
const sends = (calls: ReturnType<typeof setup>) =>
  calls.filter((c) => c.key.endsWith('/help')).map((c) => c.body as { choice: string; clientRequestId: string })
const open = async (name = 'We need help') => {
  await userEvent.click(await screen.findByRole('button', { name }))
  return within(screen.getByRole('dialog', { name: 'We need help' }))
}

describe('We need help (T-181)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
    await forget(token)
  })

  afterEach(async () => {
    vi.unstubAllGlobals()
    await forget(token)
  })

  it('offers three fixed choices on the evening message; one tap sends it and another replaces it', async () => {
    const calls = setup(evening)
    renderApp(`/p/${token}`)

    const sheet = await open()
    expect(sheet.getAllByRole('button').map((b) => b.textContent)).toEqual([
      'We couldn’t do it', 'We didn’t understand the audio', 'Please call me', 'Close',
    ])
    expect(sheet.queryByRole('textbox')).not.toBeInTheDocument()
    expect(sheet.getByRole('button', { name: 'Close' })).toHaveFocus()
    await userEvent.click(sheet.getByRole('button', { name: 'We couldn’t do it' }))
    expect(await screen.findByText('You told Shobha teacher: We couldn’t do it')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

    await userEvent.click((await open('Change what you told')).getByRole('button', { name: 'Please call me' }))
    expect(await screen.findByText('You told Shobha teacher: Please call me')).toBeInTheDocument()
    expect(sends(calls).map((s) => s.choice)).toEqual(['couldntDo', 'callMe'])
    expect(new Set(sends(calls).map((s) => s.clientRequestId)).size).toBe(2)
  })

  it.each([1, 2, 3, 4])('is there once on step %i of a catch-up', async (step) => {
    setup(catchUp)
    renderApp(`/p/${token}?step=${step}`)

    expect(await screen.findAllByRole('button', { name: 'We need help' })).toHaveLength(1)
  })

  it('keeps the sheet open when the server fails, and sends the same request again', async () => {
    let failing = true
    const calls = setup(evening, () => (failing ? 500 : 'ok'))
    renderApp(`/p/${token}`)

    const sheet = await open()
    await userEvent.click(sheet.getByRole('button', { name: 'Please call me' }))
    expect(await sheet.findByRole('alert')).toHaveTextContent('Could not send. Check the network and tap again.')
    failing = false
    await userEvent.click(sheet.getByRole('button', { name: 'Please call me' }))
    expect(await screen.findByText('You told Shobha teacher: Please call me')).toBeInTheDocument()
    expect(new Set(sends(calls).map((s) => s.clientRequestId)).size).toBe(1)
  })

  it('waits on the phone without a network (T-179)', async () => {
    setup(evening, () => 'offline')
    renderApp(`/p/${token}`)

    await userEvent.click((await open()).getByRole('button', { name: 'Please call me' }))
    expect(await screen.findByText('You told Shobha teacher: Please call me')).toBeInTheDocument()
    await waitFor(() => expect(screen.getAllByText(/^Waiting to send\./).length).toBeGreaterThan(0))
  })
})
