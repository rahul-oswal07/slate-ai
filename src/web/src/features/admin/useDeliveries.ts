import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'

export const DELIVERY_STATUSES = ['sent', 'pending', 'skipped', 'failed'] as const
export type DeliveryStatus = (typeof DELIVERY_STATUSES)[number]

/** One message to one of a family's numbers (T-154). `phone` is masked; `error` is a short code. */
export interface Delivery {
  id: string
  classId: string
  kind: 'evening' | 'todays' | 'catchUp' | 'weeklyStar'
  childId: string
  rollNo: number
  firstName: string
  slot: number
  phone: string | null
  status: DeliveryStatus
  channel: 'demo' | 'whatsapp' | null
  error: string | null
  attempts: number
  queuedAt: string
  lastTriedAt: string | null
  sentAt: string | null
  /** When it reached the phone, as Meta told us (T-200); null also when Meta hasn't said. */
  deliveredAt: string | null
}

/** What WhatsApp messages cost (T-202): an estimate from the server's price list. `unpriced` ones aren't in `amount`. */
export interface MessageCost {
  amount: number
  messages: number
  unpriced: number
}

export interface DeliveryLog {
  date: string
  deliveries: Delivery[]
  cost: { currency: string; day: MessageCost; month: MessageCost }
}

/** `GET /api/admin/deliveries`: what was queued on a day (IST); a blank day is today, a blank class all of them. */
export function useDeliveries(date: string, classId: string) {
  const query = new URLSearchParams({ ...(date && { date }), ...(classId && { classId }) }).toString()
  return useQuery({
    queryKey: ['admin', 'deliveries', date, classId],
    queryFn: () => api<DeliveryLog>(`/api/admin/deliveries${query && `?${query}`}`),
    retry: false,
  })
}

/** Tries a failed delivery again at once; the list is read again for what became of it. */
export function useRetryDelivery() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      api<void>(`/api/admin/deliveries/${encodeURIComponent(id)}/retry`, {
        method: 'POST',
        body: { clientRequestId: crypto.randomUUID() },
      }),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['admin', 'deliveries'] }),
  })
}

export interface TestSendResult {
  outcome: string
  error: string | null
  numbers: { slot: number; outcome: string; error: string | null }[]
}

/** Sends Meta's hello_world template to each number saved for one child (T-40). */
export function useTestSend() {
  return useMutation({
    mutationFn: (childId: string) =>
      api<TestSendResult>('/api/admin/whatsapp/test', {
        method: 'POST',
        body: { clientRequestId: crypto.randomUUID(), childId },
      }),
  })
}

/** What this server has for WhatsApp (T-156): secrets only as set or not. */
export interface WhatsAppSetup {
  channel: 'demo' | 'whatsapp'
  accessTokenSet: boolean
  phoneNumberIdSet: boolean
  appSecretSet: boolean
  verifyTokenSet: boolean
  chatLesson: boolean
  lastWebhookAt: string | null
  templates: { kind: Delivery['kind'] | 'chatLesson'; name: string | null; languages: string[] }[]
}

export function useWhatsAppSetup() {
  return useQuery({
    queryKey: ['admin', 'whatsapp-setup'],
    queryFn: () => api<WhatsAppSetup>('/api/admin/whatsapp/setup'),
    retry: false,
  })
}

/** Whether Meta has approved a template in one language, and whether the app sends it (T-205). */
export interface TemplateLanguage {
  language: string
  /** Meta's word in lower case; "missing" when Meta has no such template in this language. */
  status: string
  sent: boolean
  /** Sent but not approved, or approved but not sent. */
  problem: 'notApproved' | 'unused' | null
}

export interface TemplateStatuses {
  /** Anything but "ok" says why there is no list. */
  state: 'ok' | 'notSet' | 'refused' | 'unreachable'
  checkedAt: string
  templates: { kind: WhatsAppSetup['templates'][number]['kind']; name: string; languages: TemplateLanguage[] }[]
  /** Approved templates the app never uses. */
  others: string[]
}

/** Asks Meta through the server, which keeps the answer for five minutes. */
export function useTemplateStatuses() {
  return useQuery({
    queryKey: ['admin', 'whatsapp-templates'],
    queryFn: () => api<TemplateStatuses>('/api/admin/whatsapp/templates'),
    retry: false,
  })
}
