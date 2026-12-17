import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'

export type JobName = 'evening' | 'catchUps' | 'weeklyStar' | 'deliveries'

/** `held` counts classes; the others count messages (or classes, for a failed evening run). */
export type JobOutcome = { sent: number; held: number; skipped: number; failed: number }

export interface AdminJob {
  job: JobName
  ranAt: string | null
  /** The last run that had something to do; `last` is what it did. */
  didAt: string | null
  last: JobOutcome
  /** Null when the jobs are off on this server. */
  nextAt: string | null
  /** False before its send time: Run now would do nothing. */
  due: boolean
}

export interface Tonight {
  state: 'sent' | 'goes' | 'held' | 'blocked' | 'nobody'
  reason:
    | 'todaysWriting'
    | 'todaysReady'
    | 'clipWriting'
    | 'clipReady'
    | 'templateNotApproved'
    | 'lessonNotConfirmed'
    | 'noAttendance'
    | null
  /** For `goes`, null means on the next run; for `held`, while something is being written. */
  until: string | null
  absent: number
  families: number
  sent: number
}

/** An alert to the team about an evening whose sends failed (T-201): counts and a code, never who. */
export interface SendAlert {
  date: string
  kind: 'tokenRefused' | 'manyFailed' | 'nothingSent'
  raisedAt: string
  missed: number
  total: number
  /** The evening's first error code, e.g. "graph-131026". */
  error: string | null
  emailedAt: string | null
  emailTries: number
}

/** `GET /api/admin/jobs` (T-162). */
export interface AdminJobs {
  running: boolean
  stuck: boolean
  date: string
  /** "18:00:00", IST. */
  sendsAt: string
  jobs: AdminJob[]
  classes: { classId: string; tonight: Tonight }[]
  /** The last week's, newest first. */
  alerts: SendAlert[]
  /** False: this server has no address to email them to. */
  alertsByEmail: boolean
}

const jobsKey = ['admin', 'jobs'] as const

/** Read again every half minute: the jobs run every minute. */
export function useJobs() {
  return useQuery({ queryKey: jobsKey, queryFn: () => api<AdminJobs>('/api/admin/jobs'), retry: false, refetchInterval: 30_000 })
}

/** Runs one job now, with every rule it has at 6 pm; `due` false means it was too early and nothing happened. */
export function useRunJob() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (job: JobName) =>
      api<{ ran: boolean; due: boolean; outcome: JobOutcome }>(`/api/admin/jobs/${job}/run`, {
        method: 'POST',
        body: { clientRequestId: crypto.randomUUID() },
      }),
    onSettled: () => queryClient.invalidateQueries({ queryKey: jobsKey }),
  })
}
