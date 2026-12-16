import { useTranslation } from 'react-i18next'
import { Icon } from '../../components/Icon'
import { formatSchoolDate, formatSchoolTime } from './schoolTime'
import type { AttendanceDay } from './types'

const card = 'card p-[14px]'
const textButton = 'btn-link mt-2 ml-auto flex'

/**
 * The attendance part of T1 Today: where today's register came from and who is absent (FR-01, D-27, D-69).
 * Never says or implies anything was sent to SATS.
 */
export function AttendanceCard({ day, onEdit }: { day: AttendanceDay; onEdit: () => void }) {
  const { t, i18n } = useTranslation()
  const time = (value: string) => formatSchoolTime(value, i18n.language, day.date)
  // The demo class has a register every day (D-84); on a day the school is shut, say so.
  const demoNote = day.demoDayOff && (
    <p className="mb-3 flex items-start gap-2 rounded-button bg-panel p-2 text-caption text-ink-muted">
      <Icon name="calendarX" size={18} className="mt-0.5 shrink-0" />
      {t('today.attendance.demoDayOff')}
    </p>
  )

  if (day.status === 'missing') {
    return (
      <section
        aria-labelledby="attendance-title"
        className="rounded-card border-[1.5px] border-edge border-l-4 border-l-warning bg-surface p-[14px]"
      >
        {demoNote}
        <div className="flex items-start gap-3">
          <Icon name="alert" className="mt-0.5 shrink-0 text-warning" />
          <div>
            <span className="inline-block rounded-pill bg-status-needs-ear-bg px-3 py-0.5 text-label text-status-needs-ear">
              {t('today.attendance.missing.chip')}
            </span>
            <h2 id="attendance-title" className="mt-1 text-label">
              {t('today.attendance.missing.title')}
            </h2>
          </div>
        </div>
        <button
          type="button"
          onClick={onEdit}
          className="mt-3 min-h-target-primary w-full rounded-button bg-primary font-extrabold text-label text-on-primary"
        >
          {t('today.attendance.missing.action')}
        </button>
      </section>
    )
  }

  // A holiday of the school calendar (T-163, D-134): nothing to do, unless her class has school anyway.
  if (day.status === 'noSchool' && day.holiday) {
    return (
      <section aria-labelledby="attendance-title" className={card}>
        <div className="flex items-start gap-3">
          <Icon name="calendarX" className="mt-0.5 shrink-0 text-ink-muted" />
          <div className="min-w-0">
            <h2 id="attendance-title" className="text-title break-words">
              {t('today.attendance.holiday.title', { name: day.holiday.name })}
            </h2>
            <p className="mt-1 text-body text-ink-muted">
              {day.holiday.to > day.date
                ? t('today.attendance.holiday.until', { date: formatSchoolDate(day.holiday.to, i18n.language) })
                : t('today.attendance.holiday.body')}
            </p>
          </div>
        </div>
        <button type="button" onClick={onEdit} className={textButton}>
          {t('today.attendance.holiday.open')}
        </button>
      </section>
    )
  }

  if (day.status === 'waiting' || day.status === 'noSchool') {
    return (
      <section aria-labelledby="attendance-title" className={card}>
        {demoNote}
        <div className="flex items-start gap-3">
          <Icon name="clock" className="mt-0.5 shrink-0 text-ink-muted" />
          <div>
            <h2 id="attendance-title" className="text-label">
              {day.status === 'noSchool' ? t('today.attendance.noSchool') : t('today.attendance.waiting.title')}
            </h2>
            {day.status === 'waiting' && day.syncAt && day.retryAt && (
              <p className="mt-1 text-body text-ink-muted">
                {t('today.attendance.waiting.body', { syncTime: time(day.syncAt), retryTime: time(day.retryAt) })}
              </p>
            )}
          </div>
        </div>
        <button type="button" onClick={onEdit} className={textButton}>
          {t('today.attendance.waiting.markHere')}
        </button>
      </section>
    )
  }

  const names = day.children.filter((child) => day.absentChildIds.includes(child.id))
  const source =
    day.status === 'sats'
      ? t('today.attendance.source.sats', { time: day.receivedAt ? time(day.receivedAt) : '' })
      : t('today.attendance.source.manual')

  return (
    <section aria-labelledby="attendance-title" className={card}>
      {demoNote}
      <div className="flex items-start gap-3">
        <Icon name="checkCircle" className="mt-0.5 shrink-0 text-primary-strong" />
        <div className="min-w-0">
          <h2 id="attendance-title" className="text-caption text-ink-muted">
            {source}
            {day.corrected && ` · ${t('today.attendance.corrected')}`}
          </h2>
          {names.length === 0 ? (
            <p className="mt-1 text-title">{t('today.attendance.noneAbsent')}</p>
          ) : (
            <>
              <p className="mt-1 text-title">{t('today.attendance.absentCount', { n: names.length })}</p>
              <ul className="mt-2 flex flex-wrap gap-2 text-body">
                {names.map((child) => (
                  <li key={child.id} className="chip bg-error-bg text-error">
                    <Icon name="x" size={16} />
                    {child.firstName}
                  </li>
                ))}
              </ul>
            </>
          )}
          {day.satsDiffers && day.receivedAt && (
            <p className="mt-2 text-caption text-ink-muted">
              {t('today.attendance.satsLater', { time: time(day.receivedAt) })}
            </p>
          )}
        </div>
      </div>
      <button type="button" onClick={onEdit} className={textButton}>
        {t('today.attendance.correctAction')}
      </button>
    </section>
  )
}
