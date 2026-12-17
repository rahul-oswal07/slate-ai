import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { HelpfulLesson } from '../week/types'

export interface AdminHelpful {
  from: string
  to: string
  /** One line per message kind and lesson, the most No first. */
  lessons: HelpfulLesson[]
  names: Record<string, { nameKn: string; nameEn: string }>
}

/** `GET /api/admin/helpful` (T-182): for lesson days from `from` on; the last 30 days when it is blank. */
export function useHelpful(from: string) {
  return useQuery({
    queryKey: ['admin', 'helpful', from],
    queryFn: () => api<AdminHelpful>(`/api/admin/helpful${from && `?from=${from}`}`),
    retry: false,
  })
}
