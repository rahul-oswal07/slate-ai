import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { AdminApprovalsScreen } from './AdminApprovalsScreen'
import type { ClassApprovals } from './useApprovals'

const i18n = initI18n()

const at = '2026-12-14T10:00:00Z'
const done: ClassApprovals = {
  id: 'a', name: '3A', label: 'Shobha · Grade 3',
  evening: { state: 'approved', version: '4', at, by: 'Shobha', languages: [{ language: 'kn', state: 'approved' }, { language: 'te', state: 'approved' }] },
  star: { state: 'approved', version: '2', at, by: 'Shobha' },
  todays: 'sent',
  catchUps: { waiting: 0, approved: 1, sent: 2 },
}
const waiting: ClassApprovals = {
  id: 'b', name: '3B', label: 'Monika · Grade 3',
  evening: { state: 'notApproved', version: '4', at: null, by: null, languages: [{ language: 'kn', state: 'approved' }, { language: 'te', state: 'notApproved' }] },
  star: { state: 'outdated', version: '2', at, by: 'Monika' },
  todays: 'notApproved',
  catchUps: { waiting: 2, approved: 0, sent: 0 },
}

describe('AdminApprovalsScreen (T-155)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
    vi.stubGlobal('fetch', vi.fn<typeof globalThis.fetch>(async () => Response.json({ date: '2026-12-16', classes: [done, waiting] })))
    render(
      <QueryClientProvider client={createQueryClient()}>
        <MemoryRouter>
          <AdminApprovalsScreen />
        </MemoryRouter>
      </QueryClientProvider>,
    )
  })

  afterEach(() => vi.unstubAllGlobals())

  const card = async (name: string) => (await screen.findByRole('heading', { level: 2, name })).closest('li') as HTMLElement

  it('a class with everything approved has nothing waiting', async () => {
    const row = within(await card('3A · Shobha · Grade 3'))

    expect(row.getByText('Nothing waits for the teacher.')).toBeInTheDocument()
    expect(row.getAllByText('Approved Dec 14, 2026 by Shobha')).toHaveLength(2)
    expect(row.getByText('Sent')).toBeInTheDocument()
    expect(row.getByText('0 waiting for approval · 1 approved · 2 sent')).toBeInTheDocument()
  })

  it('says in a line what the teacher has to do, and an old approval is not one', async () => {
    const row = within(await card('3B · Monika · Grade 3'))

    expect(
      row.getByText("The teacher still has to approve: the evening message, the weekly star, today's message, 2 catch-ups"),
    ).toBeInTheDocument()
    expect(row.getByText('Not approved in: Telugu')).toBeInTheDocument()
    expect(row.getByText('Wording changed since Monika approved it on Dec 14, 2026, so it needs approval again')).toBeInTheDocument()
    expect(row.getByText('Ready, not approved')).toBeInTheDocument()
  })

  it('has nothing to approve, edit or send with', async () => {
    const row = within(await card('3B · Monika · Grade 3'))

    expect(row.queryByRole('button')).not.toBeInTheDocument()
    expect(row.queryByRole('link')).not.toBeInTheDocument()
  })
})
