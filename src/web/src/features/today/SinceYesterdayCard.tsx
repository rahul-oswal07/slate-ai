import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'
import { Icon } from '../../components/Icon'
import { dayName } from '../missed/ledgerText'
import { LevelTag } from './LevelTag'
import { mondayOf } from './usePastWeek'
import { type FamilyUpdate, useSinceYesterday } from './useSinceYesterday'

/** Rows before "See all". */
const SHOWN = 4

/**
 * "Since yesterday" (T-164, D-53): what families did since she last looked, the latest first; each row opens that child on
 * Missed, in the week it happened. No card when nothing happened. Today's own answers are in the table further down.
 */
export function SinceYesterdayCard({ classId, date }: { classId: string; date: string }) {
  const { t } = useTranslation()
  const updates = useSinceYesterday(classId, date)
  // Kept per class and day, so another class starts folded again.
  const [openFor, setOpenFor] = useState<string | null>(null)
  const key = `${classId} ${date}`
  if (updates.length === 0) {
    return null
  }

  const all = openFor === key || updates.length <= SHOWN
  return (
    <section aria-labelledby="updates-title" className="card flex flex-col gap-2 p-[14px]">
      <div className="flex flex-wrap items-baseline justify-between gap-x-3">
        <h2 id="updates-title" className="text-label">
          {t('today.updates.title')}
        </h2>
        <p className="text-caption text-ink-muted">{t('today.updates.count', { count: updates.length })}</p>
      </div>
      <ul aria-labelledby="updates-title" className="flex flex-col">
        {(all ? updates : updates.slice(0, SHOWN)).map((update) => (
          <li key={`${update.kind} ${update.childId} ${update.date}`} className="border-t border-divider">
            <Link
              to={`/missed/${update.childId}?week=${mondayOf(update.date)}`}
              className="flex min-h-target items-center gap-2 py-2 text-body text-ink"
            >
              <span className="flex flex-1 flex-col items-start gap-1">
                <UpdateText update={update} />
                {update.level && <LevelTag level={update.level} />}
              </span>
              <Icon name="chevronRight" size={18} className="shrink-0 text-ink-muted" />
            </Link>
          </li>
        ))}
      </ul>
      {!all && (
        <button type="button" onClick={() => setOpenFor(key)} className="btn-secondary w-full">
          {t('today.updates.seeAll', { n: updates.length })}
        </button>
      )}
    </section>
  )
}

function UpdateText({ update }: { update: FamilyUpdate }) {
  const { t, i18n } = useTranslation()
  const day = dayName(update.date, i18n.language)
  const event =
    update.kind === 'picture'
      ? t('today.updates.picture', { day })
      : update.kind === 'catchUp'
        ? t('today.updates.catchUp')
        : update.kind === 'reason'
          ? t('today.updates.reason', { day, reason: t(`parent.reason.category.${update.category ?? 'other'}`) })
          : t('today.updates.stopped')
  return (
    <span>
      <span className="font-bold">{update.firstName}</span>
      {': '}
      {event}
    </span>
  )
}
