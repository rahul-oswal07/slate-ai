import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { App } from '../../app/App'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { teacher } from '../../test/renderApp'

const i18n = initI18n()

function renderAt(url: string) {
  render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter initialEntries={[url]}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

describe('/admin: every admin page', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
    // The index asks the API nothing but who is signed in (an admin, D-131); anything else gets a 404.
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof globalThis.fetch>(async (input) =>
        String(input) === '/api/me'
          ? new Response(JSON.stringify({ ...teacher, isAdmin: true }), { headers: { 'Content-Type': 'application/json' } })
          : new Response(null, { status: 404 }),
      ),
    )
  })

  afterEach(() => vi.unstubAllGlobals())

  it('lists each page with its address and what it is for', async () => {
    renderAt('/admin')

    expect(await screen.findByRole('heading', { name: 'Admin pages' })).toBeInTheDocument()
    const list = screen.getByRole('list')
    const items = within(list).getAllByRole('listitem')
    expect(items.map((item) => within(item).getByRole('link').textContent)).toEqual(['Greetings', 'Lesson audio', 'Lesson links', 'Curriculum', 'Classes', 'Children', 'Teachers', 'School calendar', 'Approvals', 'Delivery log', 'Jobs', 'AI calls', 'Lesson feedback', 'Was it helpful?', 'Prompts and models', 'Demo', 'Under the hood'])
    expect(within(list).getByText('/admin/lesson-links')).toBeInTheDocument()
    expect(within(list).getByText(/Set the video link for each lesson/)).toBeInTheDocument()
  })

  it('links to each page by its plain address, with no key (an admin signs in, D-131)', async () => {
    renderAt('/admin')

    const links = within(await screen.findByRole('list')).getAllByRole('link')

    expect(links.map((link) => link.getAttribute('href'))).toEqual([
      '/admin/greetings',
      '/admin/lesson-audio',
      '/admin/lesson-links',
      '/admin/curriculum',
      '/admin/classes',
      '/admin/children',
      '/admin/teachers',
      '/admin/calendar',
      '/admin/approvals',
      '/admin/deliveries',
      '/admin/jobs',
      '/admin/ai-calls',
      '/admin/lesson-feedback',
      '/admin/helpful',
      '/admin/prompts',
      '/admin/demo',
      '/demo/ai',
    ])
  })

  it("lists the demo's Under the hood, /demo/ai (T-142)", async () => {
    renderAt('/admin')

    const list = await screen.findByRole('list')
    expect(within(list).getByRole('link', { name: 'Under the hood' })).toHaveAttribute('href', '/demo/ai')
    expect(within(list).getByText(/Every AI call in the demo since the last reset/)).toBeInTheDocument()
  })

  it('every admin page links back to it', async () => {
    renderAt('/admin/lesson-links')

    const nav = await screen.findByRole('navigation', { name: 'Admin pages' })
    expect(within(nav).getByRole('link', { name: 'All pages' })).toHaveAttribute('href', '/admin')
  })
})
