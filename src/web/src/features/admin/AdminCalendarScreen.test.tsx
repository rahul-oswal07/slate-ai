import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { AdminCalendarScreen } from './AdminCalendarScreen'
import type { AdminCalendar } from './useHolidays'

const i18n = initI18n()
const gandhi = { id: 'g', name: 'Gandhi Jayanti', from: '2026-10-02', to: '2026-10-02', classesWithRegister: 2 }
const dasara = { id: 'd', name: 'Dasara', from: '2026-10-19', to: '2026-10-24', classesWithRegister: 0 }
const calendar: AdminCalendar = { today: '2026-10-14', holidays: [gandhi, dasara] }

function stubApi(answer: () => Response = () => Response.json(calendar)) {
  const writes: { method: string; url: string; body: unknown }[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn<typeof globalThis.fetch>(async (input, init) => {
      if (init?.method && init.method !== 'GET') {
        writes.push({ method: init.method, url: String(input), body: init.body ? JSON.parse(String(init.body)) : null })
        return answer()
      }
      return Response.json(calendar)
    }),
  )
  return writes
}

function renderScreen() {
  render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter initialEntries={['/admin/calendar']}>
        <AdminCalendarScreen />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

describe('AdminCalendarScreen (T-163)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('lists coming and past holidays, and says when attendance was already taken', async () => {
    stubApi()
    renderScreen()

    const coming = within((await screen.findByRole('heading', { name: 'Now and coming' })).closest('section') as HTMLElement)
    expect(coming.getByText('Monday, October 19 to Saturday, October 24 2026')).toBeInTheDocument()
    expect(coming.queryByText(/already have attendance/)).not.toBeInTheDocument()
    const past = within(screen.getByRole('heading', { name: 'Past' }).closest('section') as HTMLElement)
    expect(past.getByText('Gandhi Jayanti')).toBeInTheDocument()
    expect(past.getByText(/2 classes already have attendance on these days/)).toBeInTheDocument()
  })

  it('adds a one-day holiday, and clears the form', async () => {
    const writes = stubApi()
    renderScreen()

    await userEvent.type(screen.getByLabelText('Name'), ' Deepavali ')
    await userEvent.type(screen.getByLabelText('First day'), '2026-11-08')
    await userEvent.click(screen.getByRole('button', { name: 'Add holiday' }))

    expect(await screen.findByText('Added.')).toBeInTheDocument()
    expect(writes).toEqual([
      {
        method: 'POST',
        url: '/api/admin/holidays',
        body: { clientRequestId: expect.any(String) as string, name: 'Deepavali', from: '2026-11-08', to: null },
      },
    ])
    expect(screen.getByLabelText('Name')).toHaveValue('')
  })

  it('says what is wrong before sending, and when the days are taken', async () => {
    const writes = stubApi(() => new Response(null, { status: 409 }))
    renderScreen()

    await userEvent.click(screen.getByRole('button', { name: 'Add holiday' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Write a name.')
    await userEvent.type(screen.getByLabelText('Name'), 'Break')
    await userEvent.type(screen.getByLabelText('First day'), '2026-10-24')
    await userEvent.type(screen.getByLabelText('Last day (if more than one)'), '2026-10-23')
    await userEvent.click(screen.getByRole('button', { name: 'Add holiday' }))
    expect(screen.getByRole('alert')).toHaveTextContent('The last day must be on or after the first')
    expect(writes).toHaveLength(0)

    await userEvent.clear(screen.getByLabelText('Last day (if more than one)'))
    await userEvent.click(screen.getByRole('button', { name: 'Add holiday' }))
    expect(await screen.findByText('Another holiday already has one of these days.')).toBeInTheDocument()
  })

  it('asks before removing one', async () => {
    const writes = stubApi()
    renderScreen()

    await userEvent.click(await screen.findByRole('button', { name: 'Remove Dasara' }))
    expect(screen.getByRole('button', { name: 'Keep' })).toHaveFocus()
    expect(writes).toHaveLength(0)
    await userEvent.click(screen.getByRole('button', { name: 'Remove' }))

    expect(await screen.findByRole('button', { name: 'Remove Dasara' })).toBeInTheDocument()
    expect(writes).toEqual([{ method: 'DELETE', url: '/api/admin/holidays/d', body: null }])
  })
})
