import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { AdminClassesScreen } from './AdminClassesScreen'
import type { AdminClasses } from './useAdminClasses'

const i18n = initI18n()

const data: AdminClasses = {
  classes: [
    {
      id: 'c-3a',
      name: '3A',
      grade: 3,
      medium: 'kn',
      curriculumTitle: null,
      children: 36,
      canDelete: false,
      teachers: [
        { id: 't-shobha', name: 'Shobha', main: true },
        { id: 't-monika', name: 'Monika', main: false },
      ],
    },
    {
      id: 'c-4a',
      name: '4A',
      grade: 4,
      medium: 'te',
      curriculumTitle: 'Grade 4 Maths',
      children: 0,
      canDelete: true,
      teachers: [{ id: 't-monika', name: 'Monika', main: true }],
    },
  ],
  teachers: [
    { id: 't-monika', name: 'Monika' },
    { id: 't-shobha', name: 'Shobha' },
  ],
}

type Body = { clientRequestId: string; name?: string; grade?: number; medium?: string; teacherIds?: string[]; mainTeacherId?: string }

function stubApi(writeStatus = 200) {
  const calls: { method: string; url: string; body: Body | null }[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn<typeof globalThis.fetch>(async (input, init) => {
      const method = init?.method ?? 'GET'
      calls.push({ method, url: String(input), body: init?.body ? (JSON.parse(String(init.body)) as Body) : null })
      return method === 'GET' || writeStatus === 200 ? Response.json(data) : new Response(null, { status: writeStatus })
    }),
  )
  return { writes: () => calls.filter((call) => call.method !== 'GET') }
}

function renderPage() {
  render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter>
        <AdminClassesScreen />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const card = async (name: string) =>
  (await screen.findByRole('heading', { level: 2, name })).closest('li') as HTMLElement

describe('AdminClassesScreen (T-150)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
  })

  afterEach(() => vi.unstubAllGlobals())

  it('shows each class with its children, teachers and curriculum; only an empty one can be deleted', async () => {
    stubApi()
    renderPage()

    const a = await card('3A')
    expect(within(a).getByText('Grade 3 · Kannada medium')).toBeInTheDocument()
    expect(within(a).getByText('36 children')).toBeInTheDocument()
    expect(within(a).getByText('Teachers: Shobha (main teacher), Monika')).toBeInTheDocument()
    expect(within(a).getByRole('link', { name: 'Change the curriculum of 3A' })).toHaveAttribute('href', '/admin/curriculum')
    expect(within(a).queryByRole('button', { name: 'Delete 3A' })).not.toBeInTheDocument()
    expect(within(await card('4A')).getByRole('button', { name: 'Delete 4A' })).toBeInTheDocument()
  })

  it('creates a class; the first teacher chosen is the main one until another is picked', async () => {
    const user = userEvent.setup()
    const { writes } = stubApi()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'New class' }))
    const form = screen.getByRole('region', { name: 'New class' })
    expect(within(form).getByLabelText('Name')).toHaveFocus()
    await user.type(within(form).getByLabelText('Name'), '3B')
    await user.selectOptions(within(form).getByLabelText('Medium'), 'te')
    await user.click(within(form).getByLabelText('Monika'))
    await user.click(within(form).getByLabelText('Shobha'))
    expect(within(form).getByLabelText('Main teacher')).toHaveValue('t-monika')
    await user.selectOptions(within(form).getByLabelText('Main teacher'), 'Shobha')
    await user.click(within(form).getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('button', { name: 'New class' })).toBeInTheDocument()
    const [write] = writes()
    expect(write).toMatchObject({
      method: 'POST',
      url: '/api/admin/classes',
      body: { name: '3B', grade: 3, medium: 'te', teacherIds: ['t-monika', 't-shobha'], mainTeacherId: 't-shobha' },
    })
  })

  it('asks for a name and at least one teacher before saving', async () => {
    const user = userEvent.setup()
    const { writes } = stubApi()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'New class' }))
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Give the class a name, e.g. 3A.')
    await user.type(screen.getByLabelText('Name'), '3B')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Choose at least one teacher.')
    expect(writes()).toHaveLength(0)
  })

  it('takes a teacher off a class and hands the class to the other one', async () => {
    const user = userEvent.setup()
    const { writes } = stubApi()
    renderPage()

    const a = await card('3A')
    await user.click(within(a).getByRole('button', { name: 'Edit 3A' }))
    expect(within(a).queryByLabelText('Grade')).not.toBeInTheDocument()
    await user.click(within(a).getByLabelText('Shobha'))
    await user.click(within(a).getByRole('button', { name: 'Save' }))

    expect(await within(a).findByText('Saved')).toBeInTheDocument()
    expect(writes()[0]).toMatchObject({
      method: 'PUT',
      url: '/api/admin/classes/c-3a',
      body: { name: '3A', medium: 'kn', teacherIds: ['t-monika'], mainTeacherId: 't-monika' },
    })
  })

  it('says so when the name is taken', async () => {
    const user = userEvent.setup()
    stubApi(409)
    renderPage()

    const a = await card('3A')
    await user.click(within(a).getByRole('button', { name: 'Edit 3A' }))
    await user.click(within(a).getByRole('button', { name: 'Save' }))

    expect(await within(a).findByRole('alert')).toHaveTextContent(
      'Another class of this grade and medium has that name. Use a different one.',
    )
  })

  it('asks before deleting an empty class', async () => {
    const user = userEvent.setup()
    const { writes } = stubApi()
    renderPage()

    const b = await card('4A')
    await user.click(within(b).getByRole('button', { name: 'Delete 4A' }))
    expect(within(b).getByText("Delete 4A? This can't be undone.")).toBeInTheDocument()
    expect(writes()).toHaveLength(0)
    await user.click(within(b).getByRole('button', { name: 'Yes, delete it' }))

    expect(writes()[0]?.method).toBe('DELETE')
    expect(writes()[0]?.url).toMatch(/^\/api\/admin\/classes\/c-4a\?clientRequestId=/)
  })
})
