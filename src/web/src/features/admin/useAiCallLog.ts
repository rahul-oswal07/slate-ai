import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'

export const AI_CALL_RESULTS = ['ok', 'fallback', 'checkFailed', 'failed'] as const
export type AiCallResult = (typeof AI_CALL_RESULTS)[number]

/** `cost` is in US dollars over the calls with a price, null when none has one; `unpriced` counts the others. */
export interface AiCallTotals {
  calls: number
  failed: number
  fallbacks: number
  cost: number | null
  unpriced: number
}

export interface LoggedAiCall {
  id: string
  createdAt: string
  purpose: string
  promptVersion: number | null
  model: string
  latencyMs: number
  inputTokens: number
  outputTokens: number
  cost: number | null
  result: AiCallResult
  verdict: string | null
  error: string | null
}

export interface AiCallLog {
  from: string
  to: string
  totals: AiCallTotals
  days: { date: string; totals: AiCallTotals }[]
  byPurpose: { purpose: string; totals: AiCallTotals }[]
  purposes: string[]
  calls: LoggedAiCall[]
}

/** A blank filter is left out: the last 7 days, every class, purpose and result. */
export interface AiCallFilters {
  from: string
  to: string
  classId: string
  purpose: string
  result: string
}

/** `GET /api/admin/ai-calls` (T-157). */
export function useAiCallLog(filters: AiCallFilters) {
  const query = new URLSearchParams(Object.entries(filters).filter(([, value]) => value !== '')).toString()
  return useQuery({
    queryKey: ['admin', 'ai-calls', query],
    queryFn: () => api<AiCallLog>(`/api/admin/ai-calls${query && `?${query}`}`),
    placeholderData: keepPreviousData,
    retry: false,
  })
}
