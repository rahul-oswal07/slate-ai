import { QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { AdminAiCallsScreen } from './AdminAiCallsScreen'
import type { AiCallLog, LoggedAiCall } from './useAiCallLog'

const i18n = initI18n()

const call: LoggedAiCall = {
  id: '1', createdAt: '2026-12-14T10:00:00Z', purpose: 'a3-script', promptVersion: 4, model: 'claude-opus-5-5', latencyMs: 8200,
  inputTokens: 2500, outputTokens: 900, cost: 0.0281, result: 'ok', verdict: 'valid', error: null,
}
const log: AiCallLog = {
  from: '2026-12-10', to: '2026-12-16',
  totals: { calls: 3, failed: 1, fallbacks: 1, cost: 1.5, unpriced: 1 },
  days: [{ date: '2026-12-14', totals: { calls: 3, failed: 1, fallbacks: 1, cost: 1.5, unpriced: 1 } }],
  byPurpose: [
    { purpose: 'a3-script', totals: { calls: 2, failed: 1, fallbacks: 1, cost: 1.5, unpriced: 0 } },
    { purpose: 'tts', totals: { calls: 1, failed: 0, fallbacks: 0, cost: null, unpriced: 1 } },
  ],
  purposes: ['a3-script', 'tts'],
  calls: [
    call,
    { ...call, id: '2', result: 'failed', verdict: null, error: 'Unavailable: HttpRequestException', inputTokens: 0, outputTokens: 0, cost: 0 },
    { ...call, id: '3', purpose: 'tts', promptVersion: null, model: 'bulbul:v3/ishita', inputTokens: 0, outputTokens: 0, cost: null, verdict: null },
  ],
}

describe('AdminAiCallsScreen (T-157)', () => {
  let answer: AiCallLog
  const asked: string[] = []

  beforeEach(async () => {
    await i18n.changeLanguage('en')
    answer = log
    asked.length = 0
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof globalThis.fetch>(async (input) => {
        const url = String(input)
        if (url.startsWith('/api/admin/ai-calls')) {
          asked.push(url)
          return Response.json(answer)
        }
        return Response.json({ classes: [{ id: 'class-a', name: '3A', label: 'Shobha · Grade 3', children: [] }] })
      }),
    )
  })

  afterEach(() => vi.unstubAllGlobals())

  const open = () =>
    render(
      <QueryClientProvider client={createQueryClient()}>
        <MemoryRouter>
          <AdminAiCallsScreen />
        </MemoryRouter>
      </QueryClientProvider>,
    )

  it('adds up the calls and says what the cost leaves out', async () => {
    open()

    expect(await screen.findByText('3 calls · 1 failed · 1 not used · $1.50')).toBeInTheDocument()
    expect(screen.getByText('The cost leaves out 1 call to a model without a price.')).toBeInTheDocument()
    const byPurpose = within(screen.getByRole('table', { name: 'By what for' }))
    expect(within(byPurpose.getByRole('row', { name: /Text to speech/ })).getByText('no price')).toBeInTheDocument()
    expect(within(screen.getByRole('table', { name: 'Per day' })).getByRole('row', { name: '14 Dec 3 1 1 $1.50' })).toBeInTheDocument()
  })

  it('shows each call with its cost, time, tokens and result', async () => {
    open()

    const rows = within(await screen.findByRole('list')).getAllByRole('listitem')
    const row = (index: number) => within(rows[index] as HTMLElement)
    expect(row(0).getByText('A3 Script writer')).toBeInTheDocument()
    expect(row(0).getByText('Worked')).toBeInTheDocument()
    expect(row(0).getByText('$0.0281 · 8.2 s · 2,500 tokens in, 900 out')).toBeInTheDocument()
    expect(row(0).getByText(/claude-opus-5-5 · a3-script v4/)).toBeInTheDocument()
    expect(row(1).getByText('Call failed (Unavailable: HttpRequestException)')).toBeInTheDocument()
    expect(row(2).getByText('no price · 8.2 s')).toBeInTheDocument()
  })

  it('filters by days, class, purpose and result', async () => {
    open()
    await screen.findByText(/^3 calls/)
    expect(asked).toEqual(['/api/admin/ai-calls'])
    expect(screen.getByLabelText('From')).toHaveValue('2026-12-10')

    fireEvent.change(screen.getByLabelText('From'), { target: { value: '2026-12-01' } })
    fireEvent.change(await screen.findByLabelText('Class'), { target: { value: 'class-a' } })
    fireEvent.change(screen.getByLabelText('What for'), { target: { value: 'tts' } })
    fireEvent.change(screen.getByLabelText('Result'), { target: { value: 'failed' } })

    await waitFor(() =>
      expect(asked.at(-1)).toBe('/api/admin/ai-calls?from=2026-12-01&to=2026-12-16&classId=class-a&purpose=tts&result=failed'),
    )
  })

  it('says when nothing matches', async () => {
    answer = { ...log, totals: { calls: 0, failed: 0, fallbacks: 0, cost: null, unpriced: 0 }, days: [], byPurpose: [], calls: [] }
    open()

    expect(await screen.findByText('No AI calls match.')).toBeInTheDocument()
  })
})
