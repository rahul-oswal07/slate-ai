import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { AdminChildrenScreen } from './AdminChildrenScreen'
import type { AdminChild, AdminChildren } from './useAdmin'
import type { ImportResult } from './useAdminRoster'

const i18n = initI18n()

const child = (id: string, rollNo: number, firstName: string): AdminChild => ({
  id, rollNo, firstName, homeLanguage: 'kn', consent: 'yes', stopped: false, phone: null, phone2: null, languageChanged: false,
})

const row = (line: number, name: string, problems: ImportResult['rows'][number]['problems'] = []) => ({
  line, rollNo: line, name, language: 'kn', phone: null, phone2: null, problems,
})

/** Classes 3A (Ananya, Ravi) and 4B (empty); `answer` decides what a write gets, 204 by default. */
function stubApi(answer: (url: string, body: Record<string, unknown> | null) => Response | undefined = () => undefined) {
  const classes: AdminChildren['classes'] = [
    { id: 'a', label: 'Shobha · Grade 3', name: '3A', demo: false, children: [child('c1', 1, 'Ananya'), child('c4', 4, 'Ravi')] },
    { id: 'b', label: 'Monika · Grade 4', name: '4B', demo: false, children: [] },
  ]
  const calls: { method: string; url: string; body: Record<string, unknown> | null }[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn<typeof globalThis.fetch>(async (input, init) => {
      const method = init?.method ?? 'GET'
      if (method === 'GET') {
        return Response.json({ classes })
      }
      const body = init?.body ? (JSON.parse(String(init.body)) as Record<string, unknown>) : null
      calls.push({ method, url: String(input), body })
      return answer(String(input), body) ?? new Response(null, { status: 204 })
    }),
  )
  render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter>
        <AdminChildrenScreen />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return { calls }
}

describe('Children roster (T-152)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('adds a child to the class it was opened from, and says consent comes first', async () => {
    const user = userEvent.setup()
    const { calls } = stubApi()

    await user.click(await screen.findByRole('button', { name: 'Add a child to 4B · Monika · Grade 4' }))
    expect(screen.getByLabelText('Roll number')).toHaveFocus()
    expect(screen.getByText('Nothing is sent to the family until you mark their consent as Yes.')).toBeInTheDocument()
    await user.type(screen.getByLabelText('Roll number'), '7')
    await user.type(screen.getByLabelText('First name'), 'Asha')
    await user.selectOptions(screen.getByLabelText('Home language'), 'te')
    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByText('1 child added')).toBeInTheDocument()
    expect(calls).toHaveLength(1)
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/admin/classes/b/children',
      body: { rollNo: 7, firstName: 'Asha', homeLanguage: 'te', phone: '', phone2: '' },
    })
    expect(calls[0]?.body?.clientRequestId).toBeTruthy()
  })

  it('says what is wrong and keeps what was typed', async () => {
    const user = userEvent.setup()
    stubApi(() => Response.json({ problems: ['rollTaken'] }, { status: 409 }))

    await user.click(await screen.findByRole('button', { name: 'Add a child to 3A · Shobha · Grade 3' }))
    await user.type(screen.getByLabelText('Roll number'), '4')
    await user.type(screen.getByLabelText('First name'), 'Asha')
    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('A child in this class already has this roll number.')
    expect(screen.getByLabelText('First name')).toHaveValue('Asha')
  })

  it('edits a child and moves them to another class', async () => {
    const user = userEvent.setup()
    const { calls } = stubApi()

    await user.click(await screen.findByRole('button', { name: 'Edit Ravi' }))
    await user.clear(screen.getByLabelText('Roll number'))
    await user.type(screen.getByLabelText('Roll number'), '5')
    await user.selectOptions(screen.getByLabelText('Class'), '4B · Monika · Grade 4')
    expect(screen.getByText('Moves at once. Past attendance and messages stay with the old class.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('button', { name: 'Edit Ravi' })).toBeInTheDocument()
    expect(calls[0]).toMatchObject({
      method: 'PUT',
      url: '/api/admin/children/c4',
      body: { classId: 'b', rollNo: 5, firstName: 'Ravi' },
    })
  })

  it('asks before removing a child', async () => {
    const user = userEvent.setup()
    const { calls } = stubApi()

    await user.click(await screen.findByRole('button', { name: 'Remove Ravi' }))
    expect(screen.getByText(/Remove Ravi and everything about them/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveFocus()
    expect(calls).toHaveLength(0)
    await user.click(screen.getByRole('button', { name: 'Yes, remove' }))

    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]?.method).toBe('DELETE')
    expect(calls[0]?.url).toMatch(/^\/api\/admin\/classes\/a\/children\/c4\?clientRequestId=.+/)
  })

  it('shows every row of a class list with its problems before saving, and leaves bad rows out only by choice', async () => {
    const user = userEvent.setup()
    const rows = [row(1, 'Meena'), row(2, '', ['name'])]
    const { calls } = stubApi((_, body) => Response.json({ saved: body?.save ? 1 : 0, rows }))

    await user.click(await screen.findByRole('button', { name: 'Import a class list to 4B · Monika · Grade 4' }))
    await user.upload(
      screen.getByLabelText('Class list (CSV file)'),
      new File(['1,Meena,kn\n2,,kn'], 'class.csv', { type: 'text/csv' }),
    )

    expect(await screen.findByText('1 ready to add, 1 with a problem')).toBeInTheDocument()
    expect(screen.getByText('Line 2: Enter a first name of up to 50 letters.')).toBeInTheDocument()
    expect(calls).toHaveLength(1)
    expect(calls[0]).toMatchObject({
      url: '/api/admin/classes/b/children/import',
      body: { csv: '1,Meena,kn\n2,,kn', save: false },
    })

    await user.click(screen.getByRole('button', { name: 'Add 1, leave out 1' }))
    expect(await screen.findByText('1 child added')).toBeInTheDocument()
    expect(calls[1]?.body).toMatchObject({ save: true, skipProblems: true })
  })

  it('a file with no children says so', async () => {
    const user = userEvent.setup()
    stubApi(() => Response.json({ errors: { csv: ['The file has no rows.'] } }, { status: 400 }))

    await user.click(await screen.findByRole('button', { name: 'Import a class list to 4B · Monika · Grade 4' }))
    const panel = screen.getByLabelText('Class list (CSV file)').closest('div') as HTMLElement
    await user.upload(screen.getByLabelText('Class list (CSV file)'), new File([''], 'class.csv', { type: 'text/csv' }))

    expect(await within(panel).findByRole('alert')).toHaveTextContent('No children found in this file')
    expect(within(panel).queryByRole('button', { name: /^Add/ })).not.toBeInTheDocument()
  })

  it('marks the family consent as soon as it is tapped, with when and who (T-153)', async () => {
    const user = userEvent.setup()
    const { calls } = stubApi((_, body) =>
      Response.json({
        ...child('c4', 4, 'Ravi'),
        consent: body?.consent,
        consentChangedAt: '2026-12-16T10:00:00Z',
        consentChangedBy: 'Shobha',
      }),
    )

    const group = await screen.findByRole('group', { name: "Ravi's family's consent form" })
    expect(within(group).getByRole('button', { name: 'Yes' })).toHaveAttribute('aria-pressed', 'true')
    await user.click(within(group).getByRole('button', { name: 'Yes' }))
    expect(calls).toHaveLength(0)
    await user.click(within(group).getByRole('button', { name: 'No phone' }))

    expect(await screen.findByText('Marked Dec 16, 2026 by Shobha')).toBeInTheDocument()
    expect(within(group).getByRole('button', { name: 'No phone' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByText('No consent: nothing is sent')).toBeInTheDocument()
    expect(calls).toHaveLength(1)
    expect(calls[0]).toMatchObject({ method: 'PUT', url: '/api/admin/children/c4/consent', body: { consent: 'nophone' } })
  })

  it('says when the consent could not be saved and keeps the old one', async () => {
    const user = userEvent.setup()
    stubApi(() => new Response(null, { status: 500 }))

    const group = await screen.findByRole('group', { name: "Ravi's family's consent form" })
    await user.click(within(group).getByRole('button', { name: 'No' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not save. Nothing was changed. Try again.')
    expect(within(group).getByRole('button', { name: 'Yes' })).toHaveAttribute('aria-pressed', 'true')
  })
})
