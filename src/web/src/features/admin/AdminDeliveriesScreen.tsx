import { useId, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { AdminPage, AdminQuery } from './AdminPage'
import { useAdminChildren } from './useAdmin'
import { classLabel } from './useAdminRoster'
import { WhatsAppSetupSection } from './WhatsAppSetupSection'
import { DELIVERY_STATUSES, type Delivery, type DeliveryLog, useDeliveries, useRetryDelivery, useTestSend } from './useDeliveries'

const FIELD = 'min-h-target w-full rounded-button border-2 border-border bg-canvas px-3 text-body'

/** The codes worded under `admin.deliveries.reason`; another one (Meta's, e.g. "graph-131026") is shown as it is. */
const WORDED = new Set([
  'no-recipient', 'no-values', 'no-template', 'wording-version', 'no-consent', 'stopped', 'expired', 'demo', 'not-configured',
  'timeout', 'network', 'graph-131026', 'graph-131049',
])

/**
 * /admin/deliveries (T-154; admin only, D-131): every message queued for a family's number on a day, what became of it
 * and why, with Retry on a failed one; then a test send and what is set up for WhatsApp here (T-156). Nothing here writes or changes a message (guardrail 3).
 */
export function AdminDeliveriesScreen() {
  const { t } = useTranslation()
  return (
    <AdminPage title={t('admin.deliveries.title')}>
      <Log />
      <TestSend />
      <WhatsAppSetupSection />
    </AdminPage>
  )
}

function useReason() {
  const { t } = useTranslation()
  return (code: string | null) => (code && WORDED.has(code) ? t(`admin.deliveries.reason.${code}`) : (code ?? ''))
}

function Log() {
  const { t } = useTranslation()
  const id = useId()
  const [date, setDate] = useState('')
  const [classId, setClassId] = useState('')
  const log = useDeliveries(date, classId)
  const classes = useAdminChildren()

  return (
    <>
      <p className="text-body text-ink-muted">{t('admin.deliveries.intro')}</p>
      <div className="flex flex-col gap-3 sm:flex-row">
        <div className="flex flex-1 flex-col gap-1">
          <label htmlFor={`${id}-date`} className="text-label">
            {t('admin.deliveries.day')}
          </label>
          <input
            id={`${id}-date`}
            type="date"
            value={date || (log.data?.date ?? '')}
            onChange={(event) => setDate(event.target.value)}
            className={FIELD}
          />
        </div>
        <div className="flex flex-1 flex-col gap-1">
          <label htmlFor={`${id}-class`} className="text-label">
            {t('admin.children.inClass')}
          </label>
          <select id={`${id}-class`} value={classId} onChange={(event) => setClassId(event.target.value)} className={FIELD}>
            <option value="">{t('admin.deliveries.allClasses')}</option>
            {classes.data?.classes.map((cls) => (
              <option key={cls.id} value={cls.id}>
                {classLabel(cls)}
              </option>
            ))}
          </select>
        </div>
      </div>
      <AdminQuery query={log}>
        {(data) => (
          <>
            <Deliveries deliveries={data.deliveries} />
            <Cost log={data} />
          </>
        )}
      </AdminQuery>
    </>
  )
}

function Deliveries({ deliveries }: { deliveries: Delivery[] }) {
  const { t } = useTranslation()
  if (deliveries.length === 0) {
    return <p className="text-body">{t('admin.deliveries.none')}</p>
  }
  // "Sent" counts the delivered ones too: without Meta's webhook nothing says which arrived (T-200).
  const delivered = deliveries.filter((d) => d.deliveredAt).length
  const counts = DELIVERY_STATUSES.map((status) =>
    t(`admin.deliveries.count.${status}`, { n: deliveries.filter((d) => d.status === status).length }),
  )
  if (delivered > 0) {
    counts.splice(1, 0, t('admin.deliveries.count.delivered', { n: delivered }))
  }
  return (
    <>
      <p className="text-body font-bold">{counts.join(' · ')}</p>
      <ul className="flex flex-col divide-y divide-divider rounded-card border-[1.5px] border-edge bg-surface">
        {deliveries.map((delivery) => (
          <DeliveryRow key={delivery.id} delivery={delivery} />
        ))}
      </ul>
    </>
  )
}

/** What the WhatsApp messages of the day and its month cost (T-202); nothing while none has gone by WhatsApp that month. */
function Cost({ log }: { log: DeliveryLog }) {
  const { t, i18n } = useTranslation()
  const { currency, day, month } = log.cost
  if (month.messages === 0) {
    return null
  }
  const money = (amount: number) =>
    new Intl.NumberFormat(i18n.language, { style: 'currency', currency, maximumFractionDigits: 2 }).format(amount)
  const monthName = new Date(`${log.date}T00:00:00Z`).toLocaleDateString(i18n.language, {
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  })
  return (
    <div className="flex flex-col gap-1">
      <p className="text-body font-bold tabular-nums">
        {t('admin.deliveries.cost.total', { day: money(day.amount), month: money(month.amount), name: monthName })}
      </p>
      <p className="text-caption text-ink-muted">
        {t('admin.deliveries.cost.note')}
        {month.unpriced > 0 && ` ${t('admin.deliveries.cost.unpriced', { count: month.unpriced })}`}
      </p>
    </div>
  )
}

function DeliveryRow({ delivery }: { delivery: Delivery }) {
  const { t, i18n } = useTranslation()
  const retry = useRetryDelivery()
  const reason = useReason()
  const time = (iso: string) =>
    new Date(iso).toLocaleTimeString(i18n.language, { hour: 'numeric', minute: '2-digit', timeZone: 'Asia/Kolkata' })
  const failed = delivery.status === 'failed'

  return (
    <li className="flex flex-col gap-1 p-3">
      <span className="text-body font-bold">
        {delivery.rollNo} · {delivery.firstName} · {t(`admin.deliveries.kind.${delivery.kind}`)}
      </span>
      <span className="text-body tabular-nums">
        {t('admin.children.number', { slot: delivery.slot })} · {delivery.phone ?? t('admin.children.notSet')}
      </span>
      <span className={`text-body ${failed ? 'text-error' : ''}`}>
        {delivery.deliveredAt
          ? t('admin.deliveries.delivered', { time: time(delivery.deliveredAt) })
          : [t(`admin.deliveries.status.${delivery.status}`), reason(delivery.error)].filter(Boolean).join(': ')}
      </span>
      <span className="text-caption text-ink-muted">
        {t('admin.deliveries.queued', { time: time(delivery.queuedAt) })}
        {delivery.lastTriedAt &&
          ` · ${t('admin.deliveries.tried', { count: delivery.attempts, time: time(delivery.lastTriedAt) })}`}
        {delivery.channel && ` · ${t(`admin.deliveries.channel.${delivery.channel}`)}`}
      </span>
      {retry.isError && (
        <p role="alert" className="text-caption text-error">
          {t('admin.deliveries.retryFailed')}
        </p>
      )}
      {failed && (
        <button
          type="button"
          disabled={retry.isPending}
          onClick={() => retry.mutate(delivery.id)}
          aria-label={t('admin.deliveries.retryFor', { name: delivery.firstName, slot: delivery.slot })}
          className="btn-secondary w-auto self-start"
        >
          {t('admin.deliveries.retry')}
        </button>
      )}
    </li>
  )
}

/** Meta's own hello_world to the numbers of one child's family, to check the WhatsApp setup (T-40). */
function TestSend() {
  const { t } = useTranslation()
  const id = useId()
  const classes = useAdminChildren()
  const send = useTestSend()
  const reason = useReason()
  const [childId, setChildId] = useState('')
  const withNumber = (classes.data?.classes ?? []).flatMap((cls) =>
    cls.children
      .filter((child) => child.phone || child.phone2)
      .map((child) => ({ id: child.id, label: `${child.firstName} · ${classLabel(cls)}` })),
  )

  return (
    <section aria-labelledby={`${id}-title`} className="flex flex-col gap-2 border-t border-divider pt-4">
      <h2 id={`${id}-title`} className="text-label">
        {t('admin.deliveries.test.title')}
      </h2>
      <p id={`${id}-hint`} className="text-body text-ink-muted">
        {t('admin.deliveries.test.hint')}
      </p>
      {classes.data && withNumber.length === 0 ? (
        <p className="text-body">{t('admin.deliveries.test.noNumbers')}</p>
      ) : (
        <form
          className="flex flex-col gap-2"
          onSubmit={(event) => {
            event.preventDefault()
            send.mutate(childId)
          }}
        >
          <label htmlFor={`${id}-child`} className="text-label">
            {t('admin.deliveries.test.child')}
          </label>
          <select
            id={`${id}-child`}
            value={childId}
            aria-describedby={`${id}-hint`}
            onChange={(event) => {
              send.reset()
              setChildId(event.target.value)
            }}
            className={FIELD}
          >
            <option value="">{t('admin.deliveries.test.choose')}</option>
            {withNumber.map((child) => (
              <option key={child.id} value={child.id}>
                {child.label}
              </option>
            ))}
          </select>
          <button type="submit" disabled={childId === '' || send.isPending} className="btn-secondary w-auto self-start">
            {t('admin.deliveries.test.send')}
          </button>
        </form>
      )}
      {send.isError && (
        <p role="alert" className="text-caption text-error">
          {t('admin.deliveries.test.failed')}
        </p>
      )}
      {send.data && (
        <output className="flex flex-col text-body">
          {send.data.numbers.length === 0 && reason(send.data.error)}
          {send.data.numbers.map((number) => (
            <span key={number.slot}>
              {t('admin.children.number', { slot: number.slot })}:{' '}
              {[
                t(`admin.deliveries.status.${number.outcome === 'sent' || number.outcome === 'skipped' ? number.outcome : 'failed'}`),
                reason(number.error),
              ]
                .filter(Boolean)
                .join(': ')}
            </span>
          ))}
        </output>
      )}
    </section>
  )
}
