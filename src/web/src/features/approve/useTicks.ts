import { skipToken, useQuery, useQueryClient } from '@tanstack/react-query'
import type { CatchUpPackage } from './types'

/** The version she ticked, per catch-up. */
type Ticks = Record<string, number>

const NONE: Ticks = {}
const ticksKey = (classId: string) => ['approve-ticks', classId] as const

/**
 * Her ticks (T-166): made on each catch-up, counted on the list. Kept in the app's memory only, so a reload or signing out
 * forgets them and she checks again. A tick belongs to the version she read: a new version clears it (T3, B-03).
 */
export function useTicks(classId: string) {
  const queryClient = useQueryClient()
  const { data: ticks = NONE } = useQuery<Ticks>({
    queryKey: ticksKey(classId),
    queryFn: skipToken,
    staleTime: Infinity,
    gcTime: Infinity,
  })

  return {
    isTicked: (pkg: CatchUpPackage) => pkg.status === 'ready' && ticks[pkg.id] === pkg.scriptVersion,
    setTicked: (pkg: CatchUpPackage, ticked: boolean) =>
      queryClient.setQueryData<Ticks>(ticksKey(classId), (current = NONE) => {
        const { [pkg.id]: _, ...others } = current
        return ticked ? { ...others, [pkg.id]: pkg.scriptVersion } : others
      }),
  }
}
