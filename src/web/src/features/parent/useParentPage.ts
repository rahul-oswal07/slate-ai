import { type QueryClient, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useLiveQuery } from 'dexie-react-hooks'
import { useEffect, useRef } from 'react'
import { api, ApiError, NetworkError } from '../../api/client'
import { db } from '../../offline/db'
import { forget, keepClips, keepPage, keptPage, loadClips, sendTap, sendWaiting } from './kept'
import type { HelpChoice, ParentCatchUp, ParentEvening, ParentWeeklyStar, PictureAnswer, ReasonCategory, RecentLesson } from './types'

/** Every kind of page a family's link opens. */
export type ParentPage = ParentCatchUp | ParentEvening | ParentWeeklyStar

export const parentKey = (token: string) => ['parent', token] as const

/** Without data React Query would hold a request back: here it must fail at once, so the kept page opens (T-179). */
const networkMode = 'always'

/** The page, and whether it came from the phone because there is no network (T-179). */
export type OpenedPage = ParentPage & { fromPhone?: boolean }

/**
 * What the family's link opens; a 410 is the "link is old" view, a 404 "link doesn't work". Answers still waiting go
 * first, so the page that comes back has them. Once opened, the page and its clips are kept on the phone and open
 * without a network until the link expires (T-179).
 */
export function useParentPage(token: string) {
  return useQuery({
    queryKey: parentKey(token),
    queryFn: async (): Promise<OpenedPage> => {
      try {
        // One the server can't take now waits on; it must not keep the page from opening.
        await sendWaiting(token).catch(() => {})
        const page = await api<ParentPage>(`/api/p/${token}`)
        await keepPage(token, page)
        await loadClips(token)
        if (!page.stopped) {
          void keepClips(token, page)
        }
        return page
      } catch (error) {
        if (error instanceof NetworkError) {
          const kept = await keptPage(token)
          if (kept) {
            await loadClips(token)
            return { ...kept, fromPhone: true }
          }
        } else if (error instanceof ApiError && (error.status === 404 || error.status === 410)) {
          await forget(token)
        }
        throw error
      }
    },
    retry: false,
    networkMode,
  })
}

const RETRY_MS = 30_000

/** Answers on this phone still waiting to send; while there are any, or the page came from the phone, it tries again. */
export function useWaiting(token: string, fromPhone: boolean, refetch: () => unknown) {
  const waiting = useLiveQuery(() => db.familyTaps.where('token').equals(token).count().catch(() => 0), [token], 0)
  const again = useRef(refetch)
  useEffect(() => {
    again.current = refetch
  })
  const needed = waiting > 0 || fromPhone
  useEffect(() => {
    if (!needed) {
      return
    }
    const run = () => void again.current()
    window.addEventListener('online', run)
    // A weak signal often comes back without an "online" event.
    const timer = setInterval(run, RETRY_MS)
    return () => {
      window.removeEventListener('online', run)
      clearInterval(timer)
    }
  }, [needed])
  return waiting
}

/** Shows an answer on the page, and on the kept page too: reopened without a network, it must still be there. */
function usePageUpdate(token: string) {
  const queryClient: QueryClient = useQueryClient()
  return (change: (page: ParentPage) => ParentPage) => {
    const page = queryClient.setQueryData<OpenedPage>(parentKey(token), (before) => before && change(before))
    if (page) {
      const { fromPhone: _, ...kept } = page
      void keepPage(token, kept as ParentPage)
    }
  }
}

/** The child's messages whose links still open (T-183), newest first. Asked again at each visit: a lesson may be done since. */
export function useRecentLessons(token: string) {
  return useQuery({
    queryKey: [...parentKey(token), 'recent'],
    queryFn: () => api<{ lessons: RecentLesson[] }>(`/api/p/${token}/recent`),
    retry: false,
    staleTime: 0,
    networkMode,
  })
}

/** What a submit returns (D-108): which try it was and whether both are used. Never right or wrong. */
export type SubmitResult = { attempt: number; locked: boolean; waiting?: boolean }

/** Without a network the phone counts the try itself; the server counts again when it arrives. */
const nextTry = (used: number): SubmitResult => ({ attempt: used + 1, locked: used + 1 >= 2 })

/**
 * Submits the child's choice on today's picture question (T-90, D-108). One clientRequestId per submit: kept across
 * Try again after a dropped connection (so it can't count twice), new after a submit that went through.
 */
export function usePicture(token: string) {
  const queryClient = useQueryClient()
  const update = usePageUpdate(token)
  const requestId = useRef(crypto.randomUUID())
  return useMutation({
    networkMode,
    mutationFn: (sign: PictureAnswer) => {
      const page = queryClient.getQueryData<ParentPage>(parentKey(token))
      const first = page?.kind === 'evening' ? page.todaysMessage?.picture?.firstAnswer : null
      return sendTap(token, 'picture', { sign, clientRequestId: requestId.current }, nextTry(first == null ? 0 : 1))
    },
    onSuccess: (result, sign) => {
      requestId.current = crypto.randomUUID()
      update((page) =>
        page.kind === 'evening' && page.todaysMessage?.picture
          ? {
              ...page,
              todaysMessage: {
                ...page.todaysMessage,
                picture: {
                  ...page.todaysMessage.picture,
                  ...(result.attempt === 1 ? { firstAnswer: sign } : { secondAnswer: sign }),
                  locked: result.locked,
                },
              },
            }
          : page,
      )
    },
  })
}

/**
 * Submits the picture the child chose on the catch-up (P3, D-108), with the same request-ID rule as `usePicture`. The
 * response never says right or wrong.
 */
export function useAnswer(token: string) {
  const queryClient = useQueryClient()
  const update = usePageUpdate(token)
  const requestId = useRef(crypto.randomUUID())
  return useMutation({
    networkMode,
    mutationFn: (choiceId: number) => {
      const page = queryClient.getQueryData<ParentPage>(parentKey(token))
      const answered = page?.kind === 'catchUp' && page.answered
      return sendTap(token, 'answer', { choiceId, clientRequestId: requestId.current }, nextTry(answered ? 1 : 0))
    },
    onSuccess: (result, choiceId) => {
      requestId.current = crypto.randomUUID()
      update((page) => (page.kind === 'catchUp' ? { ...page, answered: true, choiceId, locked: result.locked } : page))
    },
  })
}

/**
 * "Was this helpful?" on Done (T-182): one answer per link, and a later tap replaces it. Try again after a failure keeps
 * its clientRequestId; the other answer is a new request.
 */
export function useHelpful(token: string) {
  const update = usePageUpdate(token)
  const request = useRef<{ helpful: boolean; id: string } | null>(null)
  return useMutation({
    networkMode,
    mutationFn: (helpful: boolean) => {
      if (request.current?.helpful !== helpful) {
        request.current = { helpful, id: crypto.randomUUID() }
      }
      return sendTap(token, 'helpful', { helpful, clientRequestId: request.current.id }, { helpful })
    },
    onSuccess: ({ helpful }) => {
      request.current = null
      update((page) => (page.kind === 'weeklyStar' ? page : { ...page, helpful }))
    },
  })
}

/** "We need help" (T-181): one choice per link, the latest counts. Without a network it waits on the phone (T-179). */
export function useHelp(token: string) {
  const update = usePageUpdate(token)
  const request = useRef<{ choice: HelpChoice; id: string } | null>(null)
  return useMutation({
    networkMode,
    mutationFn: (choice: HelpChoice) => {
      if (request.current?.choice !== choice) {
        request.current = { choice, id: crypto.randomUUID() }
      }
      return sendTap(token, 'help', { choice, clientRequestId: request.current.id }, { choice })
    },
    onSuccess: ({ choice }) => {
      request.current = null
      update((page) => (page.kind === 'weeklyStar' ? page : { ...page, help: choice }))
    },
  })
}

/** Stop these messages / Start them again (FR-19, D-19). Afterwards the page is fetched again. */
export function useStop(token: string) {
  const queryClient = useQueryClient()
  return useMutation({
    networkMode,
    mutationFn: (stop: boolean) =>
      api<{ stopped: boolean }>(`/api/p/${token}/${stop ? 'stop' : 'restart'}`, {
        method: 'POST',
        body: { clientRequestId: crypto.randomUUID() },
      }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: parentKey(token) }),
  })
}

/**
 * Sends why the child was away (FR-21). One clientRequestId per visit, so Try again can't count twice; a later tap
 * with a different picture replaces the reason on the server.
 */
export function useReason(token: string) {
  const update = usePageUpdate(token)
  const requestId = useRef(crypto.randomUUID())
  return useMutation({
    networkMode,
    mutationFn: (category: ReasonCategory) =>
      sendTap(token, 'reason', { category, clientRequestId: requestId.current }, { category }),
    onSuccess: ({ category }) => {
      // The next change of mind is a new request.
      requestId.current = crypto.randomUUID()
      update((page) => (page.kind === 'evening' ? { ...page, reason: category } : page))
    },
  })
}
