import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n } from '../../i18n'
import { fakeApi, renderApp, teacher } from '../../test/renderApp'

const i18n = initI18n()

describe('AdminGate (T-148, D-131)', () => {
  beforeEach(async () => {
    localStorage.clear()
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('signed out: offers sign-in and comes back to the same admin page afterwards', async () => {
    let signedIn = false
    const calls = fakeApi({
      'GET /api/me': () => (signedIn ? { status: 200, body: { ...teacher, isAdmin: true } } : { status: 401 }),
      'POST /api/auth/pin': () => {
        signedIn = true
        return { status: 200, body: { ...teacher, isAdmin: true } }
      },
      'GET /api/admin/children': () => ({ status: 200, body: { classes: [] } }),
    })
    renderApp('/admin/children')

    expect(await screen.findByText("Sign in with an admin's phone number and PIN to open these pages.")).toBeInTheDocument()
    expect(calls.some((c) => c.key.includes('/api/admin/'))).toBe(false)
    await userEvent.click(screen.getByRole('link', { name: 'Sign in' }))
    await userEvent.type(await screen.findByLabelText('Mobile number'), '9000000000')
    await userEvent.type(screen.getByLabelText('PIN'), '2468')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Children and phone numbers' })).toBeInTheDocument()
  })

  it('signed in as a teacher who is not an admin: says so, shows no data and offers log out', async () => {
    const calls = fakeApi({
      'GET /api/me': () => ({ status: 200, body: { ...teacher, isAdmin: false } }),
      'POST /api/auth/logout': () => ({ status: 204 }),
    })
    renderApp('/admin/children')

    expect(await screen.findByText(/This account can't open the admin pages/)).toBeInTheDocument()
    expect(calls.some((c) => c.key.includes('/api/admin/'))).toBe(false)
    await userEvent.click(screen.getByRole('button', { name: 'Log out' }))

    expect(await screen.findByLabelText('Mobile number')).toBeInTheDocument()
    expect(calls.some((c) => c.key === 'POST /api/auth/logout')).toBe(true)
  })

  it('signed in as an admin: opens the page, and its nav logs out', async () => {
    const calls = fakeApi({
      'GET /api/me': () => ({ status: 200, body: { ...teacher, isAdmin: true } }),
      'POST /api/auth/logout': () => ({ status: 204 }),
    })
    renderApp('/admin')

    expect(await screen.findByRole('heading', { level: 1, name: 'Admin pages' })).toBeInTheDocument()
    expect(screen.getAllByRole('link', { name: 'Greetings' }).length).toBeGreaterThan(0)
    await userEvent.click(screen.getByRole('button', { name: 'Log out' }))

    expect(await screen.findByLabelText('Mobile number')).toBeInTheDocument()
    expect(calls.some((c) => c.key === 'POST /api/auth/logout')).toBe(true)
  })

  it('a teacher cached before isAdmin existed waits for the server instead of showing "can not open"', async () => {
    localStorage.setItem('slate.me', JSON.stringify(teacher))
    fakeApi({ 'GET /api/me': () => ({ status: 200, body: { ...teacher, isAdmin: true } }) })
    renderApp('/admin')

    expect(await screen.findByRole('heading', { level: 1, name: 'Admin pages' })).toBeInTheDocument()
    expect(screen.queryByText(/This account can't open/)).not.toBeInTheDocument()
  })
})

describe('adminNext', () => {
  it('accepts only admin paths on this site', async () => {
    const { adminNext } = await import('../auth/session')
    expect(adminNext('/admin')).toBe('/admin')
    expect(adminNext('/admin/children')).toBe('/admin/children')
    expect(adminNext('/admin/lesson-audio?date=2026-11-12')).toBe('/admin/lesson-audio?date=2026-11-12')
    expect(adminNext('/today')).toBeNull()
    expect(adminNext('https://evil.example/admin')).toBeNull()
    expect(adminNext('//evil.example/admin')).toBeNull()
    expect(adminNext('/admin\\@evil.example')).toBeNull()
    expect(adminNext('/adminx')).toBeNull()
    expect(adminNext(null)).toBeNull()
  })
})
