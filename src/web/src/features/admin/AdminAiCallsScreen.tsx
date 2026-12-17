import { useId, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { shortDate } from '../demo/demoText'
import { AdminPage, AdminQuery } from './AdminPage'
import { useAdminChildren } from './useAdmin'
import { classLabel } from './useAdminRoster'
import { AI_CALL_RESULTS, type AiCallFilters, type AiCallLog, type AiCallTotals, type LoggedAiCall, useAiCallLog } from './useAiCallLog'

const FIELD = 'min-h-target w-full rounded-button border-2 border-border bg-canvas px-3 text-body'
const NO_FILTERS: AiCallFilters = { from: '', to: '', classId: '', purpose: '', result: '' }

/**
 * /admin/ai-calls (T-157; admin only, D-131): every call to Claude and Sarvam over some days, with what it cost and how
 * it ended. Prompts, transcripts and names are never logged, so none can show here.
 */
export function AdminAiCallsScreen() {
  const { t } = useTranslation()
  const [filters, setFilters] = useState(NO_FILTERS)
  const log = useAiCallLog(filters)
  return (
    <AdminPage title={t('admin.aiCalls.title')}>
      <p className="text-body text-ink-muted">{t('admin.aiCalls.intro')}</p>
      <Filters filters={filters} log={log.data} onChange={(change) => setFilters({ ...filters, ...change })} />
      <AdminQuery query={log}>{(data) => <Log log={data} />}</AdminQuery>
    </AdminPage>
  )
}

function Filters({ filters, log, onChange }: { filters: AiCallFilters; log?: AiCallLog; onChange: (change: Partial<AiCallFilters>) => void }) {
  const { t } = useTranslation()
  const id = useId()
  const purposeName = usePurposeName()
  const classes = useAdminChildren()
  // The chosen purpose stays in the list when the new days have none of it.
  const purposes = [...new Set([...(log?.purposes ?? []), filters.purpose].filter(Boolean))]

  return (
    <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
      {(['from', 'to'] as const).map((end) => (
        <div key={end} className="flex flex-col gap-1">
          <label htmlFor={`${id}-${end}`} className="text-label">
            {t(`admin.aiCalls.${end}`)}
          </label>
          <input
            id={`${id}-${end}`}
            type="date"
            value={filters[end] || (log?.[end] ?? '')}
            // Both days go together: one alone would be read against the default of the other.
            onChange={(event) => onChange({ from: log?.from ?? '', to: log?.to ?? '', ...pick(filters), [end]: event.target.value })}
            className={FIELD}
          />
        </div>
      ))}
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-class`} className="text-label">
          {t('admin.children.inClass')}
        </label>
        <select
          id={`${id}-class`}
          value={filters.classId}
          aria-describedby={`${id}-class-hint`}
          onChange={(event) => onChange({ classId: event.target.value })}
          className={FIELD}
        >
          <option value="">{t('admin.deliveries.allClasses')}</option>
          {classes.data?.classes.map((cls) => (
            <option key={cls.id} value={cls.id}>
              {classLabel(cls)}
            </option>
          ))}
        </select>
        <span id={`${id}-class-hint`} className="text-caption text-ink-muted">
          {t('admin.aiCalls.classHint')}
        </span>
      </div>
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-purpose`} className="text-label">
          {t('admin.aiCalls.purpose')}
        </label>
        <select id={`${id}-purpose`} value={filters.purpose} onChange={(event) => onChange({ purpose: event.target.value })} className={FIELD}>
          <option value="">{t('admin.aiCalls.all')}</option>
          {purposes.map((purpose) => (
            <option key={purpose} value={purpose}>
              {purposeName(purpose)}
            </option>
          ))}
        </select>
      </div>
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-result`} className="text-label">
          {t('admin.aiCalls.resultLabel')}
        </label>
        <select id={`${id}-result`} value={filters.result} onChange={(event) => onChange({ result: event.target.value })} className={FIELD}>
          <option value="">{t('admin.aiCalls.all')}</option>
          {AI_CALL_RESULTS.map((result) => (
            <option key={result} value={result}>
              {t(`admin.aiCalls.result.${result}`)}
            </option>
          ))}
        </select>
      </div>
    </div>
  )
}

/** The days already chosen. */
const pick = ({ from, to }: AiCallFilters) => ({ ...(from && { from }), ...(to && { to }) })

function Log({ log }: { log: AiCallLog }) {
  const { t, i18n } = useTranslation()
  const purposeName = usePurposeName()
  const cost = useCost()
  if (log.totals.calls === 0) {
    return <p className="text-body">{t('admin.aiCalls.none')}</p>
  }
  return (
    <>
      <p className="text-body font-bold">
        {[
          t('admin.aiCalls.calls', { count: log.totals.calls }),
          t('admin.aiCalls.failedCount', { n: log.totals.failed }),
          t('admin.aiCalls.fallbackCount', { n: log.totals.fallbacks }),
          cost(log.totals.cost),
        ].join(' · ')}
      </p>
      {log.totals.unpriced > 0 && (
        <p className="text-caption text-ink-muted">{t('admin.aiCalls.unpriced', { count: log.totals.unpriced })}</p>
      )}
      <TotalsTable
        title={t('admin.aiCalls.perDay')}
        first={t('admin.aiCalls.day')}
        rows={log.days.map((day) => ({ key: day.date, name: shortDate(day.date, i18n.language), totals: day.totals }))}
      />
      <TotalsTable
        title={t('admin.aiCalls.perPurpose')}
        first={t('admin.aiCalls.purpose')}
        rows={log.byPurpose.map((row) => ({ key: row.purpose, name: purposeName(row.purpose), totals: row.totals }))}
      />
      <h2 className="text-label">{t('admin.aiCalls.list')}</h2>
      {log.calls.length < log.totals.calls && (
        <p className="text-caption text-ink-muted">{t('admin.aiCalls.newest', { n: log.calls.length })}</p>
      )}
      <ul className="flex flex-col divide-y divide-divider rounded-card border-[1.5px] border-edge bg-surface">
        {log.calls.map((call) => (
          <CallRow key={call.id} call={call} />
        ))}
      </ul>
    </>
  )
}

function TotalsTable({ title, first, rows }: { title: string; first: string; rows: { key: string; name: string; totals: AiCallTotals }[] }) {
  const { t } = useTranslation()
  const cost = useCost()
  return (
    <table className="w-full text-left text-caption tabular-nums">
      <caption className="pb-1 text-left text-label">{title}</caption>
      <thead>
        <tr className="border-b-2 border-border align-bottom">
          <th scope="col" className="py-2 pr-2">{first}</th>
          <th scope="col" className="p-2 text-right">{t('admin.aiCalls.column.calls')}</th>
          <th scope="col" className="p-2 text-right">{t('admin.aiCalls.column.failed')}</th>
          <th scope="col" className="p-2 text-right">{t('admin.aiCalls.column.fallbacks')}</th>
          <th scope="col" className="py-2 pl-2 text-right">{t('admin.aiCalls.column.cost')}</th>
        </tr>
      </thead>
      <tbody>
        {rows.map(({ key, name, totals }) => (
          <tr key={key} className="border-b border-divider align-top">
            <th scope="row" className="py-2 pr-2 font-normal break-words">{name}</th>
            <td className="p-2 text-right">{totals.calls}</td>
            <td className={`p-2 text-right ${totals.failed > 0 ? 'font-bold text-error' : ''}`}>{totals.failed}</td>
            <td className="p-2 text-right">{totals.fallbacks}</td>
            <td className="py-2 pl-2 text-right">{cost(totals.cost)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function CallRow({ call }: { call: LoggedAiCall }) {
  const { t, i18n } = useTranslation()
  const purposeName = usePurposeName()
  const cost = useCost()
  const time = new Date(call.createdAt).toLocaleString(i18n.language === 'en' ? 'en-IN' : i18n.language, {
    day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit', timeZone: 'Asia/Kolkata',
  })
  // The log's own codes ("fallback:name", "Unavailable: …"), as stored.
  const detail = call.error ?? call.verdict
  return (
    <li className="flex flex-col gap-1 p-3">
      <span className="text-body font-bold">{purposeName(call.purpose)}</span>
      <span className={`text-body break-words ${call.result === 'failed' ? 'text-error' : ''}`}>
        {t(`admin.aiCalls.result.${call.result}`)}
        {call.result !== 'ok' && detail && ` (${detail})`}
      </span>
      <span className="text-caption tabular-nums">
        {[
          cost(call.cost),
          t('demo.ai.seconds', { s: (call.latencyMs / 1000).toFixed(1) }),
          (call.inputTokens > 0 || call.outputTokens > 0) &&
            t('admin.aiCalls.tokens', {
              input: call.inputTokens.toLocaleString('en-IN'),
              output: call.outputTokens.toLocaleString('en-IN'),
            }),
        ]
          .filter(Boolean)
          .join(' · ')}
      </span>
      <span className="text-caption break-words text-ink-muted">
        {[time, call.model, call.promptVersion !== null && t('demo.ai.prompt', { id: call.purpose, version: call.promptVersion })]
          .filter(Boolean)
          .join(' · ')}
      </span>
    </li>
  )
}

/** "A3 Script writer" for a prompt with a worded name, else its ID. */
function usePurposeName() {
  const { t } = useTranslation()
  return (purpose: string) => t(`demo.purpose.${purpose}`, { defaultValue: purpose })
}

/** "$1.24", "$0.0031" for small sums, or "no price". */
function useCost() {
  const { t } = useTranslation()
  return (dollars: number | null) =>
    dollars === null ? t('admin.aiCalls.noPrice') : `$${dollars.toFixed(dollars > 0 && dollars < 0.1 ? 4 : 2)}`
}
