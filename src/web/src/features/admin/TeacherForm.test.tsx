import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { AdminTeachersScreen } from './AdminTeachersScreen'
import type { AdminTeacher, TeacherRefused } from './useAdmin'

const i18n = initI18n()

const monika: AdminTeacher = {
  id: 't-monika', name: 'Monika', classLabel: null, consentAt: null, greetingSeconds: null, phone: '9123456788', switchedOffAt: null,
}

type Body = { clientRequestId: string; name?: string; phone?: string; pin?: string; classIds?: string[]; off?: boolean }

/** The teachers and classes API; each write changes the list, or is refused with `refuse`. */
function stubApi(refuse?: TeacherRefused) {
  let rows = [monika]
  const writes: { method: string; url: string; body: Body }[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn<typeof globalThis.fetch>(async (input, init) => {
      const url = String(input)
      if (!init?.body) {
        return url === '/api/admin/classes'
          ? Response.json({
              classes: [{ id: 'c-3a', name: '3A', grade: 3, medium: 'kn', curriculumTitle: null, children: 36, canDelete: false, teachers: [] }],
              teachers: [],
            })
          : Response.json(rows)
      }
      const body = JSON.parse(String(init.body)) as Body
      writes.push({ method: init.method ?? '', url, body })
      if (refuse) {
        return Response.json(refuse, { status: 409 })
      }
      if (url === '/api/admin/teachers') {
        rows = [...rows, { ...monika, id: body.clientRequestId, name: body.name ?? '', phone: body.phone }]
        return Response.json(rows[1])
      }
      const current = rows[0] ?? monika
      const changed =
        body.off === undefined
          ? { ...current, name: body.name ?? '', phone: body.phone }
          : { ...current, switchedOffAt: body.off ? '2026-12-16T10:00:00Z' : null }
      rows = [changed]
      return Response.json(changed)
    }),
  )
  return writes
}

function renderPage() {
  render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter>
        <AdminTeachersScreen />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const card = async (name: string) =>
  (await screen.findByRole('heading', { level: 2, name })).closest('li') as HTMLElement

describe('Teachers: add, edit, switch off (T-151)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('adds a teacher with her phone, first PIN and classes', async () => {
    const user = userEvent.setup()
    const writes = stubApi()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Add teacher' }))
    const form = screen.getByRole('region', { name: 'Add teacher' })
    await user.type(within(form).getByLabelText('Name'), 'Asha')
    await user.type(within(form).getByLabelText('Mobile number'), '98450 12345')
    await user.type(within(form).getByLabelText('First PIN'), '4815')
    await user.type(within(form).getByLabelText('First PIN again'), '4815')
    await user.click(await within(form).findByLabelText('3A · Grade 3 · Kannada medium'))
    await user.click(within(form).getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('heading', { level: 2, name: 'Asha' })).toBeInTheDocument()
    expect(writes[0]).toMatchObject({
      method: 'POST',
      url: '/api/admin/teachers',
      body: { name: 'Asha', phone: '98450 12345', pin: '4815', classIds: ['c-3a'] },
    })
  })

  it('says what to fix before anything is sent', async () => {
    const user = userEvent.setup()
    const writes = stubApi()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Add teacher' }))
    const save = screen.getByRole('button', { name: 'Save' })
    await user.click(save)
    expect(screen.getByRole('alert')).toHaveTextContent("Type the teacher's name.")
    await user.type(screen.getByLabelText('Name'), 'Asha')
    await user.click(save)
    expect(screen.getByRole('alert')).toHaveTextContent('Enter a 10-digit mobile number.')
    await user.type(screen.getByLabelText('Mobile number'), '9845012345')
    await user.click(save)
    expect(screen.getByRole('alert')).toHaveTextContent('The PIN is 4 to 6 digits.')
    await user.type(screen.getByLabelText('First PIN'), '4815')
    await user.click(save)
    expect(screen.getByRole('alert')).toHaveTextContent('The two PINs are different.')
    expect(writes).toHaveLength(0)
  })

  it('edits her name and phone, and says when the phone is taken', async () => {
    const user = userEvent.setup()
    const writes = stubApi({ reason: 'phone-taken' })
    renderPage()

    const her = await card('Monika')
    expect(within(her).getByText('Signs in with 9123456788')).toBeInTheDocument()
    await user.click(within(her).getByRole('button', { name: 'Edit Monika' }))
    const form = await card('Monika')
    expect(within(form).queryByLabelText('First PIN')).not.toBeInTheDocument()
    await user.clear(within(form).getByLabelText('Mobile number'))
    await user.type(within(form).getByLabelText('Mobile number'), '9000000000')
    await user.click(within(form).getByRole('button', { name: 'Save' }))

    expect(await within(form).findByRole('alert')).toHaveTextContent(
      'Another teacher signs in with this number. Use a different one, or change hers first.',
    )
    expect(writes[0]).toMatchObject({ method: 'PUT', url: '/api/admin/teachers/t-monika', body: { name: 'Monika', phone: '9000000000' } })
  })

  it('asks before switching her off, then offers to switch her on again', async () => {
    const user = userEvent.setup()
    const writes = stubApi()
    renderPage()

    await user.click(within(await card('Monika')).getByRole('button', { name: 'Switch off Monika' }))
    expect(within(await card('Monika')).getByText(/She can't sign in until you switch her on again/)).toBeInTheDocument()
    expect(writes).toHaveLength(0)
    await user.click(within(await card('Monika')).getByRole('button', { name: 'Yes, switch her off' }))

    expect(await screen.findByText(/^Switched off/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Reset PIN for Monika' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Switch on Monika' }))
    expect(await screen.findByRole('button', { name: 'Switch off Monika' })).toBeInTheDocument()
    expect(writes.map((write) => write.body.off)).toEqual([true, false])
  })

  it('names the classes that need another main teacher first', async () => {
    const user = userEvent.setup()
    stubApi({ reason: 'main-teacher', classes: ['3A', '3B'] })
    renderPage()

    await user.click(within(await card('Monika')).getByRole('button', { name: 'Switch off Monika' }))
    await user.click(within(await card('Monika')).getByRole('button', { name: 'Yes, switch her off' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'She is the main teacher of 3A, 3B. Choose another main teacher on the Classes page first.',
    )
  })
})
