import type { TFunction } from 'i18next'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'
import { Icon } from '../../components/Icon'
import type { Chapter } from '../lessons/types'
import { dayName, lessonNames } from '../missed/ledgerText'
import { LevelTag } from './LevelTag'
import { mondayOf } from './usePastWeek'
import { type FamilyUpdate, useSinceYesterday } from './useSinceYesterday'

/** Rows before "See all". */
const SHOWN = 4

/**
 * "Since yesterday" (T-164, D-53): what families did since she last looked: those asking for help first (T-181), then the
 * latest. Each row opens that child on Missed, in the week it happened. No card when nothing happened. Today's own answers are in the table further down.
 */
export function SinceYesterdayCard({ classId, date, chapters }: { classId: string; date: string; chapters: Chapter[] }) {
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
          <li key={`${update.kind} ${update.childId} ${update.at}`} className="border-t border-divider">
            <Link
              to={`/missed/${update.childId}?week=${mondayOf(update.date)}`}
              className="flex min-h-target items-center gap-2 py-2 text-body text-ink"
            >
              <span className="flex flex-1 flex-col items-start gap-1">
                <UpdateText update={update} chapters={chapters} />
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

function UpdateText({ update, chapters }: { update: FamilyUpdate; chapters: Chapter[] }) {
  const { t, i18n } = useTranslation()
  const lessons = lessonNames(chapters, update.competencyIds ?? [], i18n.language).join(', ')
  return (
    <span>
      <span className="font-bold">{update.firstName}</span>
      {': '}
      {eventText(t, update, dayName(update.date, i18n.language))}
      {lessons && <span className="block text-caption text-ink-muted">{lessons}</span>}
    </span>
  )
}

function eventText(t: TFunction, update: FamilyUpdate, day: string) {
  switch (update.kind) {
    case 'picture':
      return t('today.updates.picture', { day })
    case 'catchUp':
      return t('today.updates.catchUp')
    case 'reason':
      return t('today.updates.reason', { day, reason: t(`parent.reason.category.${update.category}`) })
    case 'help':
      return t('today.updates.help', { choice: t(`parent.help.choice.${update.category}`) })
    case 'stopped':
      return t('today.updates.stopped')
  }
}
