import { useTranslation } from 'react-i18next'
import type { Chapter } from '../lessons/types'
import { dayName, lessonNames } from '../missed/ledgerText'
import type { HelpfulLesson } from './types'

/**
 * What families said to "Was this helpful?" this week (T-182): how many said yes and no to each message, counted in code.
 * Never who. No card when nobody answered.
 */
export function HelpfulCard({ lessons, chapters }: { lessons: HelpfulLesson[] | null | undefined; chapters: Chapter[] }) {
  const { t, i18n } = useTranslation()
  if (!lessons || lessons.length === 0) {
    return null
  }
  return (
    <section aria-labelledby="helpful-title" className="flex flex-col gap-2 rounded-card border-[1.5px] border-edge bg-surface p-4">
      <h2 id="helpful-title" className="text-title">
        {t('week.helpful.title')}
      </h2>
      <ul className="flex flex-col">
        {lessons.map((lesson) => (
          <li
            key={`${lesson.kind} ${lesson.date} ${lesson.competencyIds.join()}`}
            className="flex flex-col gap-1 border-b border-divider py-2 last:border-b-0"
          >
            <span className="text-caption text-ink-muted">
              {lesson.kind === 'catchUp' ? t('week.helpful.catchUp') : dayName(lesson.date, i18n.language)}
            </span>
            <span className="text-body">{lessonNames(chapters, lesson.competencyIds, i18n.language).join(', ')}</span>
            <span className="text-label">{t('week.helpful.counts', { yes: lesson.yes, no: lesson.no })}</span>
          </li>
        ))}
      </ul>
      <p className="text-caption text-ink-muted">{t('week.helpful.countsOnly')}</p>
    </section>
  )
}
