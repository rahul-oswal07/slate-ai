import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'

export type ApprovalState = 'approved' | 'notApproved' | 'outdated'
export type TodaysState = 'none' | 'writing' | 'notApproved' | 'approved' | 'sent' | 'failed'

/** One class's approvals (T-155). An approval of an older version is `outdated`: nothing is sent on it. */
export interface ClassApprovals {
  id: string
  name: string
  label: string
  evening: {
    state: ApprovalState
    version: string
    at: string | null
    by: string | null
    languages: { language: string; state: ApprovalState }[]
  }
  star: { state: ApprovalState; version: string; at: string | null; by: string | null }
  todays: TodaysState
  catchUps: { waiting: number; approved: number; sent: number }
}

export function useApprovals() {
  return useQuery({
    queryKey: ['admin', 'approvals'],
    queryFn: () => api<{ date: string; classes: ClassApprovals[] }>('/api/admin/approvals'),
    retry: false,
  })
}
