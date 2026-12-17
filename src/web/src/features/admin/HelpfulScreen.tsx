import { useId, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { shortDate } from '../demo/demoText'
import { AdminPage, AdminQuery } from './AdminPage'
import { type AdminHelpful, useHelpful } from './useHelpful'

/**
 * /admin/helpful (T-182; admin only, D-131): how many families said each lesson's message was helpful, over every class,
 * the most No first. Counts only: no class, child or family.
 */
export function HelpfulScreen() {
  const { t } = useTranslation()
  const id = useId()
  const [from, setFrom] = useState('')
  const helpful = useHelpful(from)
  return (
    <AdminPage title={t('admin.helpful.title')}>
      <p className="text-body text-ink-muted">{t('admin.helpful.intro')}</p>
      <div className="flex flex-col gap-1">
        <label htmlFor={id} className="text-label">
          {t('admin.lessonFeedback.from')}
        </label>
        <input
          id={id}
          type="date"
          value={from}
          onChange={(event) => setFrom(event.target.value)}
          className="min-h-target rounded-button border-2 border-border bg-canvas px-3 text-body"
        />
      </div>
      <AdminQuery query={helpful}>{(data) => <Lessons helpful={data} />}</AdminQuery>
    </AdminPage>
  )
}

function Lessons({ helpful }: { helpful: AdminHelpful }) {
  const { t, i18n } = useTranslation()
  const { lessons, names } = helpful
  const name = (id: string) => (i18n.language === 'kn' ? names[id]?.nameKn : names[id]?.nameEn) ?? id
  return (
    <>
      <p className="text-caption text-ink-muted">
        {t('admin.helpful.days', { from: shortDate(helpful.from, i18n.language), to: shortDate(helpful.to, i18n.language) })}
      </p>
      {lessons.length === 0 ? (
        <p className="text-body">{t('admin.helpful.none')}</p>
      ) : (
        <ul className="flex flex-col divide-y divide-divider rounded-card border-[1.5px] border-edge bg-surface">
          {lessons.map((lesson) => (
            <li key={`${lesson.kind} ${lesson.competencyIds.join()}`} className="flex flex-col gap-1 p-3">
              <span className="text-caption text-ink-muted">
                {t(lesson.kind === 'catchUp' ? 'week.helpful.catchUp' : 'admin.helpful.todays')}
              </span>
              <span className="text-body font-bold">{lesson.competencyIds.map(name).join(', ')}</span>
              <span className="text-body">{t('week.helpful.counts', { yes: lesson.yes, no: lesson.no })}</span>
            </li>
          ))}
        </ul>
      )}
    </>
  )
}
