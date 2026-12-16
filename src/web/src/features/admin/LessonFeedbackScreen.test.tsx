import { QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { createQueryClient } from '../../app/queryClient'
import { initI18n } from '../../i18n'
import { LessonFeedbackScreen } from './LessonFeedbackScreen'
import type { LessonFeedback, LessonFeedbackCase } from './useLessonFeedback'

const i18n = initI18n()

const replaced: LessonFeedbackCase = {
  id: 'feedback-1', transcript: 'ಕೂಡಿಸುವುದು', expected: 'M3.SUB.BORROW', alsoAcceptable: ['X.UNKNOWN'], outcome: 'replaced',
  matchStatus: 'mapped', matched: ['M3.ADD.CARRY'], confidence: 0.86, classId: 'class-a', date: '2026-12-14', inEval: true,
}
const accepted: LessonFeedbackCase = {
  ...replaced, id: 'feedback-2', expected: 'M3.ADD.CARRY', alsoAcceptable: [], outcome: 'accepted', confidence: null, inEval: false,
}
const lessons = {
  'M3.ADD.CARRY': { nameKn: 'ದಶಕ ಸಹಿತ ಸಂಕಲನ', nameEn: 'Addition with carrying' },
  'M3.SUB.BORROW': { nameKn: 'ದಶಕ ಸಹಿತ ವ್ಯವಕಲನ', nameEn: 'Subtraction with borrowing' },
}

describe('LessonFeedbackScreen (T-158)', () => {
  let answer: LessonFeedback
  const asked: string[] = []
  const saved: Blob[] = []
  const { createObjectURL, revokeObjectURL } = URL

  beforeEach(async () => {
    await i18n.changeLanguage('en')
    answer = { cases: [replaced, accepted], lessons }
    asked.length = 0
    saved.length = 0
    URL.createObjectURL = vi.fn<(blob: Blob) => string>((blob) => {
      saved.push(blob)
      return 'blob:cases'
    }) as typeof URL.createObjectURL
    URL.revokeObjectURL = vi.fn<() => void>()
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof globalThis.fetch>(async (input) => {
        const url = String(input)
        if (url.startsWith('/api/admin/lesson-feedback')) {
          asked.push(url)
          return Response.json(answer)
        }
        return Response.json({ classes: [{ id: 'class-a', name: '3A', label: 'Shobha · Grade 3', children: [] }] })
      }),
    )
  })

  afterEach(() => {
    Object.assign(URL, { createObjectURL, revokeObjectURL })
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
  })

  const open = () =>
    render(
      <QueryClientProvider client={createQueryClient()}>
        <MemoryRouter>
          <LessonFeedbackScreen />
        </MemoryRouter>
      </QueryClientProvider>,
    )

  it('shows what the AI matched beside what she confirmed, and how many she changed', async () => {
    open()

    expect(await screen.findByText('Teachers changed 1 of 2 matches')).toBeInTheDocument()
    const rows = screen.getAllByRole('listitem')
    const row = (index: number) => within(rows[index] as HTMLElement)
    expect(await row(0).findByText('14 Dec · 3A · Shobha · Grade 3')).toBeInTheDocument()
    expect(row(0).getByText('Chose another lesson')).toBeInTheDocument()
    expect(row(0).getByText('AI matched · 86% sure')).toBeInTheDocument()
    expect(row(0).getByText('Addition with carrying')).toBeInTheDocument()
    expect(row(0).getByText('Subtraction with borrowing, X.UNKNOWN')).toBeInTheDocument()
    expect(row(1).getByText('Confirmed as matched')).toBeInTheDocument()
    expect(row(1).queryByText('Teacher confirmed')).not.toBeInTheDocument()
  })

  it('downloads the cases the eval can run and says how many it left out', async () => {
    open()

    fireEvent.click(await screen.findByRole('button', { name: 'Download 1 case' }))

    expect(screen.getByText(/^1 is left out of the download/)).toBeInTheDocument()
    expect(saved).toHaveLength(1)
    expect(JSON.parse(await (saved[0] as Blob).text())).toEqual({ cases: [replaced] })
    expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:cases')
  })

  it('asks for the days from a date', async () => {
    open()
    await screen.findByText(/^Teachers changed/)

    fireEvent.change(screen.getByLabelText('Lesson days from'), { target: { value: '2026-12-01' } })

    await waitFor(() => expect(asked).toEqual(['/api/admin/lesson-feedback', '/api/admin/lesson-feedback?from=2026-12-01']))
  })

  it('says when there are none', async () => {
    answer = { cases: [], lessons: {} }
    open()

    expect(await screen.findByText('No confirmed voice notes in these days.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Download/ })).not.toBeInTheDocument()
  })
})
