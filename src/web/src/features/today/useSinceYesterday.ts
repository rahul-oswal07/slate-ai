import { useQuery } from '@tanstack/react-query'
import { api, NetworkError } from '../../api/client'
import { db, saveSnapshot } from '../../offline/db'
import type { HelpChoice, ReasonCategory } from '../parent/types'
import type { Level } from './useTodaysAnswers'

/** One thing a family did (T-164). `date`: the message's day, the day away, or the day it happened. */
export type FamilyUpdate = {
  childId: string
  firstName: string
  date: string
  at: string
  /** For the two kinds of answer. */
  level?: Level | null
  /** For help: the lessons the message was about. */
  competencyIds?: string[] | null
} & (
  | { kind: 'picture' | 'catchUp' | 'stopped' }
  | { kind: 'reason'; category: ReasonCategory }
  /** "We need help" (T-181). */
  | { kind: 'help'; category: HelpChoice }
)

/**
 * GET …/since-yesterday (T-164, D-53): what families did since she last opened Today, those asking for help first,
 * then the latest; offline, the last copy. Once it has loaded, the server notes that she opened Today for this class, which moves tomorrow's window only.
 */
export function useSinceYesterday(classId: string, date: string) {
  const url = `/api/classes/${classId}/since-yesterday`
  const updates = useQuery({
    queryKey: ['since-yesterday', classId, date],
    queryFn: async () => {
      const key = `since-yesterday:${classId}:${date}`
      try {
        const body = await api<{ updates: FamilyUpdate[] }>(url)
        await saveSnapshot(key, body)
        return body
      } catch (error) {
        const snapshot = error instanceof NetworkError ? await db.snapshots.get(key) : undefined
        if (!snapshot) {
          throw error
        }
        return snapshot.value as { updates: FamilyUpdate[] }
      }
    },
    enabled: classId !== '',
    retry: false,
  })
  useQuery({
    queryKey: ['today-opened', classId, date],
    queryFn: async () => {
      await api(`${url}/opened`, { method: 'POST', body: { clientRequestId: crypto.randomUUID() } })
      return true
    },
    enabled: updates.isSuccess,
    retry: false,
    // Once a day for each class while the app stays open.
    staleTime: Infinity,
    gcTime: Infinity,
  })
  return updates.data?.updates ?? []
}
