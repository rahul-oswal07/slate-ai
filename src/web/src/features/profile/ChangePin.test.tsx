import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n } from '../../i18n'
import { fakeApi, renderApp, teacher, type FakeRoute } from '../../test/renderApp'

const i18n = initI18n()

function profile(answer: FakeRoute, me: object = teacher) {
  const calls = fakeApi({ 'GET /api/me': () => ({ status: 200, body: me }), 'POST /api/me/pin': answer })
  renderApp('/profile')
  return () => calls.filter((c) => c.key === 'POST /api/me/pin')
}

async function fill(current: string, next: string, again = next) {
  await userEvent.click(await screen.findByRole('button', { name: 'Change PIN' }))
  await userEvent.type(screen.getByLabelText('Your PIN now'), current)
  await userEvent.type(screen.getByLabelText('New PIN'), next)
  await userEvent.type(screen.getByLabelText('New PIN again'), again)
  await userEvent.click(screen.getByRole('button', { name: 'Set the new PIN' }))
}

describe('ChangePin on Profile (T-174)', () => {
  beforeEach(async () => {
    localStorage.clear()
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('changes the PIN with the current one, then closes and says so', async () => {
    const posts = profile(() => ({ status: 204 }))
    await fill('2468', '135790')

    expect(await screen.findByText('Your PIN is changed.')).toBeInTheDocument()
    expect(screen.queryByLabelText('Your PIN now')).not.toBeInTheDocument()
    expect(posts()).toHaveLength(1)
  })

  it('sends nothing when the two new PINs differ or are the one in use', async () => {
    const posts = profile(() => ({ status: 204 }))
    await fill('2468', '1357', '1358')
    expect(screen.getByRole('alert')).toHaveTextContent('The two PINs are different.')

    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    await fill('2468', '2468')
    expect(screen.getByRole('alert')).toHaveTextContent('must be different from the one you have now')
    expect(posts()).toHaveLength(0)
  })

  it('says when the current PIN is wrong, with focus back on it', async () => {
    profile(() => ({ status: 400, body: { errors: { currentPin: ['Wrong PIN.'] } } }))
    await fill('9999', '1357')

    expect(await screen.findByRole('alert')).toHaveTextContent('That isn’t your PIN now.')
    expect(screen.getByLabelText('Your PIN now')).toHaveFocus()
    expect(screen.getByLabelText('Your PIN now')).toHaveValue('')
  })

  it('says until when it is locked after too many wrong ones', async () => {
    profile(() => ({ status: 429, body: { lockedUntil: '2026-10-21T04:15:00Z' } }))
    await fill('9999', '1357')

    expect(await screen.findByRole('alert')).toHaveTextContent(/Too many wrong PINs\. Try again after .+\./)
  })

  it('offers no change to a shared demo login (D-135)', async () => {
    profile(() => ({ status: 204 }), { ...teacher, demo: { sampleVoiceNote: true } })

    expect(await screen.findByText(/only an admin can change its PIN/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Change PIN' })).not.toBeInTheDocument()
  })
})
