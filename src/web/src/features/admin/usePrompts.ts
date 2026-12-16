import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { AiCallResult } from './useAiCallLog'

/** The newest call on this server; `detail` is the log's own code. */
export interface LastAiCall {
  at: string
  promptVersion: number | null
  model: string
  result: AiCallResult
  detail: string | null
}

/** `GET /api/admin/prompts` (T-159): keys only as set or not, never a prompt's text. */
export interface PromptsAndModels {
  fakes: boolean
  claudeKeySet: boolean
  sarvamKeySet: boolean
  prompts: { id: string; version: number; modelKey: string; model: string; lastCall: LastAiCall | null }[]
  speechToText: { model: string; lastCall: LastAiCall | null }
  textToSpeech: { model: string; lastCall: LastAiCall | null }
  voice: string
  pace: number
}

export function usePrompts() {
  return useQuery({
    queryKey: ['admin', 'prompts'],
    queryFn: () => api<PromptsAndModels>('/api/admin/prompts'),
    retry: false,
  })
}
