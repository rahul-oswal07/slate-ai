import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'

export interface AdminHoliday {
  id: string
  name: string
  from: string
  /** The last day; the same as `from` for one day. */
  to: string
  /** Classes with a register on one of its days: it stays, and the day counts for them (D-134). */
  classesWithRegister: number
}

/** `GET /api/admin/holidays` (T-163). */
export interface AdminCalendar {
  today: string
  holidays: AdminHoliday[]
}

const holidaysKey = ['admin', 'holidays'] as const

export function useHolidays() {
  return useQuery({ queryKey: holidaysKey, queryFn: () => api<AdminCalendar>('/api/admin/holidays'), retry: false })
}

/** Adds one; a retry of the same form keeps its `requestId`. 409: another holiday has one of its days. */
export function useAddHoliday() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ requestId, name, from, to }: { requestId: string; name: string; from: string; to: string | null }) =>
      api<AdminCalendar>('/api/admin/holidays', { method: 'POST', body: { clientRequestId: requestId, name, from, to } }),
    onSuccess: (calendar) => queryClient.setQueryData(holidaysKey, calendar),
  })
}

export function useRemoveHoliday() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<AdminCalendar>(`/api/admin/holidays/${encodeURIComponent(id)}`, { method: 'DELETE' }),
    onSuccess: (calendar) => queryClient.setQueryData(holidaysKey, calendar),
  })
}
