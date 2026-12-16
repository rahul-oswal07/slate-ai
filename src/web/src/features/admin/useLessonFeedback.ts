import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'

/** One confirmation of a lesson over A1's match, as an A1 eval case (T-102). */
export interface LessonFeedbackCase {
  id: string
  transcript: string | null
  expected: string
  alsoAcceptable: string[]
  outcome: 'accepted' | 'edited' | 'replaced'
  matchStatus: 'mapped' | 'low'
  matched: string[]
  confidence: number | null
  classId: string
  date: string
  /** The A1 eval can run it (T-158). */
  inEval: boolean
}

export interface LessonFeedback {
  cases: LessonFeedbackCase[]
  lessons: Record<string, { nameKn: string; nameEn: string }>
}

/** The most the API returns: the newest ones. */
export const MAX_CASES = 500

/** `GET /api/admin/lesson-feedback`: for lesson days from `from` on; all of them when it is blank. */
export function useLessonFeedback(from: string) {
  return useQuery({
    queryKey: ['admin', 'lesson-feedback', from],
    queryFn: () => api<LessonFeedback>(`/api/admin/lesson-feedback${from && `?from=${from}`}`),
    retry: false,
  })
}

/** The cases the A1 eval can run, as its case file (`evals/cases/a1-lesson-mapping.json`). */
export function evalFile(cases: LessonFeedbackCase[]) {
  return `${JSON.stringify({ cases: cases.filter((c) => c.inEval) }, null, 2)}\n`
}
