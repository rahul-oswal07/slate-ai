import { readdirSync } from 'node:fs'
import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { PromptsAdminScreen } from './PromptsAdminScreen'
import type { PromptsAndModels } from './usePrompts'

const i18n = initI18n()

const at = '2026-12-14T10:00:00Z'
const page: PromptsAndModels = {
  fakes: false, claudeKeySet: true, sarvamKeySet: true,
  prompts: [
    { id: 'a1-lesson-mapping', version: 3, modelKey: 'Mapping', model: 'claude-sonnet-5-5', lastCall: { at, promptVersion: 3, model: 'claude-sonnet-5-5', result: 'ok', detail: 'valid' } },
    { id: 'a3-script', version: 4, modelKey: 'Script', model: 'claude-opus-5-5', lastCall: { at, promptVersion: 3, model: 'claude-opus-5-5', result: 'fallback', detail: 'fallback:name' } },
    { id: 'a4-check', version: 3, modelKey: 'Check', model: 'claude-haiku-5-5', lastCall: null },
  ],
  speechToText: { model: 'saaras:v4', lastCall: null },
  textToSpeech: { model: 'bulbul:v3', lastCall: { at, promptVersion: null, model: 'bulbul:v3/priya', result: 'failed', detail: 'Rejected: x' } },
  voice: 'priya', pace: 1,
}

describe('PromptsAdminScreen (T-159)', () => {
  const open = (answer: PromptsAndModels) => {
    vi.stubGlobal('fetch', vi.fn<typeof globalThis.fetch>(async () => Response.json(answer)))
    render(
      <QueryClientProvider client={createQueryClient()}>
        <MemoryRouter>
          <PromptsAdminScreen />
        </MemoryRouter>
      </QueryClientProvider>,
    )
  }

  beforeEach(() => i18n.changeLanguage('en'))
  afterEach(() => vi.unstubAllGlobals())

  const row = async (name: string) => within((await screen.findByText(name)).closest('li') as HTMLElement)

  it('shows each prompt with its version, model, purpose and last use', async () => {
    open(page)

    const a1 = await row('A1 Lesson mapping')
    expect(a1.getByText('a1-lesson-mapping v3 · claude-sonnet-5-5')).toBeInTheDocument()
    expect(a1.getByText('Finds the lesson in the book from her voice note or photo.')).toBeInTheDocument()
    expect(a1.getByText(/^Last used 14 Dec 2026, .*: Worked$/)).toBeInTheDocument()
    expect((await row('A3 Script writer')).getByText(/: Output not used \(fallback:name\) · that was version 3$/)).toBeInTheDocument()
    expect((await row('A4 Verifier')).getByText('Not used on this server yet')).toBeInTheDocument()
    const tts = await row('Text to speech (Sarvam)')
    expect(tts.getByText('bulbul:v3 · voice priya, speed 1')).toBeInTheDocument()
    expect(tts.getByText(/: Call failed \(Rejected: x\)$/)).toBeInTheDocument()
    expect(screen.queryByText(/key is not set/)).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'See every AI call' })).toHaveAttribute('href', '/admin/ai-calls')
  })

  it('says what a missing key stops', async () => {
    open({ ...page, claudeKeySet: false, sarvamKeySet: false })

    expect(await screen.findByText(/^Claude's key is not set/)).toBeInTheDocument()
    expect(screen.getByText(/^Sarvam's key is not set/)).toBeInTheDocument()
  })

  it('says when AI is faked, which needs no keys', async () => {
    open({ ...page, fakes: true, claudeKeySet: false })

    expect(await screen.findByText(/^AI is switched off/)).toBeInTheDocument()
    expect(screen.queryByText(/key is not set/)).not.toBeInTheDocument()
  })

  it('every prompt file has a name and says what it is for', () => {
    const ids = readdirSync('../../prompts').filter((f) => f.endsWith('.md') && f !== 'README.md').map((f) => f.slice(0, -3))

    expect(ids.length).toBeGreaterThan(0)
    expect(ids.filter((id) => !i18n.exists(`demo.purpose.${id}`) || !i18n.exists(`admin.prompts.about.${id}`))).toEqual([])
  })
})
