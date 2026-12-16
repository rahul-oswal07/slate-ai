import { QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { HelpfulScreen } from './HelpfulScreen'
import type { AdminHelpful } from './useHelpful'

const i18n = initI18n()

describe('HelpfulScreen (T-182)', () => {
  let answer: AdminHelpful
  const asked: string[] = []

  beforeEach(async () => {
    await i18n.changeLanguage('en')
    asked.length = 0
    answer = {
      from: '2026-11-17',
      to: '2026-12-17',
      lessons: [
        { kind: 'todays', date: '2026-12-14', competencyIds: ['M3.SUB.BORROW'], yes: 1, no: 4 },
        { kind: 'catchUp', date: '2026-12-07', competencyIds: ['M3.ADD.CARRY', 'X.GONE'], yes: 6, no: 0 },
      ],
      names: {
        'M3.ADD.CARRY': { nameKn: 'ಸಂಕಲನ', nameEn: 'Addition with carrying' },
        'M3.SUB.BORROW': { nameKn: 'ವ್ಯವಕಲನ', nameEn: 'Subtraction with borrowing' },
      },
    }
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof globalThis.fetch>(async (input) => {
        asked.push(String(input))
        return Response.json(answer)
      }),
    )
  })

  afterEach(() => vi.unstubAllGlobals())

  const open = () =>
    render(
      <QueryClientProvider client={createQueryClient()}>
        <MemoryRouter>
          <HelpfulScreen />
        </MemoryRouter>
      </QueryClientProvider>,
    )

  it('lists yes and no per lesson as the API orders them, and can look from another day', async () => {
    open()

    const subtraction = (await screen.findByText('Subtraction with borrowing')).closest('li')
    expect(subtraction).toHaveTextContent('Today’s message')
    expect(subtraction).toHaveTextContent('1 yes · 4 no')
    const addition = screen.getByText('Addition with carrying, X.GONE').closest('li')
    expect(addition).toHaveTextContent(/Weekly catch-up.+6 yes · 0 no/)

    fireEvent.change(screen.getByLabelText('Lesson days from'), { target: { value: '2026-10-01' } })
    await waitFor(() => expect(asked.at(-1)).toBe('/api/admin/helpful?from=2026-10-01'))
  })

  it('says so when no family answered', async () => {
    answer = { ...answer, lessons: [], names: {} }
    open()
    expect(await screen.findByText('No family answered in these days.')).toBeInTheDocument()
  })
})
