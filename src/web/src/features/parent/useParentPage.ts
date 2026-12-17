import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef } from 'react'
import { api } from '../../api/client'
import type { ParentCatchUp, ParentEvening, ParentWeeklyStar, PictureAnswer, ReasonCategory, RecentLesson } from './types'

/** Every kind of page a family's link opens. */
export type ParentPage = ParentCatchUp | ParentEvening | ParentWeeklyStar

export const parentKey = (token: string) => ['parent', token] as const

/** What the family's link opens. Online only (D-70); a 410 is the "link is old" view, a 404 "link doesn't work". */
export function useParentPage(token: string) {
  return useQuery({
    queryKey: parentKey(token),
    queryFn: () => api<ParentPage>(`/api/p/${token}`),
    retry: false,
  })
}

/** The child's messages whose links still open (T-183), newest first. Asked again at each visit: a lesson may be done since. */
export function useRecentLessons(token: string) {
  return useQuery({
    queryKey: [...parentKey(token), 'recent'],
    queryFn: () => api<{ lessons: RecentLesson[] }>(`/api/p/${token}/recent`),
    retry: false,
    staleTime: 0,
  })
}

/** What a submit returns (D-108): which try it was and whether both are used. Never right or wrong. */
export type SubmitResult = { attempt: number; locked: boolean }

/**
 * Submits the child's choice on today's picture question (T-90, D-108). One clientRequestId per submit: kept across
 * Try again after a dropped connection (so it can't count twice), new after a submit that went through.
 */
export function usePicture(token: string) {
  const queryClient = useQueryClient()
  const requestId = useRef(crypto.randomUUID())
  return useMutation({
    mutationFn: (sign: PictureAnswer) =>
      api<SubmitResult>(`/api/p/${token}/picture`, {
        method: 'POST',
        body: { sign, clientRequestId: requestId.current },
      }),
    onSuccess: (result, sign) => {
      requestId.current = crypto.randomUUID()
      queryClient.setQueryData<ParentPage>(parentKey(token), (page) =>
        page?.kind === 'evening' && page.todaysMessage?.picture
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
  const requestId = useRef(crypto.randomUUID())
  return useMutation({
    mutationFn: (choiceId: number) =>
      api<SubmitResult>(`/api/p/${token}/answer`, {
        method: 'POST',
        body: { choiceId, clientRequestId: requestId.current },
      }),
    onSuccess: (result, choiceId) => {
      requestId.current = crypto.randomUUID()
      queryClient.setQueryData<ParentPage>(parentKey(token), (page) =>
        page?.kind === 'catchUp' ? { ...page, answered: true, choiceId, locked: result.locked } : page,
      )
    },
  })
}

/**
 * "Was this helpful?" on Done (T-182): one answer per link, and a later tap replaces it. Try again after a failure keeps
 * its clientRequestId; the other answer is a new request.
 */
export function useHelpful(token: string) {
  const queryClient = useQueryClient()
  const request = useRef<{ helpful: boolean; id: string } | null>(null)
  return useMutation({
    mutationFn: (helpful: boolean) => {
      if (request.current?.helpful !== helpful) {
        request.current = { helpful, id: crypto.randomUUID() }
      }
      return api<{ helpful: boolean }>(`/api/p/${token}/helpful`, {
        method: 'POST',
        body: { helpful, clientRequestId: request.current.id },
      })
    },
    onSuccess: ({ helpful }) => {
      request.current = null
      queryClient.setQueryData<ParentPage>(parentKey(token), (page) =>
        page && page.kind !== 'weeklyStar' ? { ...page, helpful } : page,
      )
    },
  })
}

/** Stop these messages / Start them again (FR-19, D-19). Afterwards the page is fetched again. */
export function useStop(token: string) {
  const queryClient = useQueryClient()
  return useMutation({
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
  const queryClient = useQueryClient()
  const requestId = useRef(crypto.randomUUID())
  return useMutation({
    mutationFn: (category: ReasonCategory) =>
      api<{ category: ReasonCategory }>(`/api/p/${token}/reason`, {
        method: 'POST',
        body: { category, clientRequestId: requestId.current },
      }),
    onSuccess: ({ category }) => {
      // The next change of mind is a new request.
      requestId.current = crypto.randomUUID()
      queryClient.setQueryData<ParentPage>(parentKey(token), (page) =>
        page?.kind === 'evening' ? { ...page, reason: category } : page,
      )
    },
  })
}
