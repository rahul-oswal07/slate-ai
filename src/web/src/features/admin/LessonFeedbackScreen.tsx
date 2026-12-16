import { useId, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { shortDate } from '../demo/demoText'
import { AdminPage, AdminQuery } from './AdminPage'
import { useAdminChildren } from './useAdmin'
import { classLabel } from './useAdminRoster'
import { evalFile, type LessonFeedback, type LessonFeedbackCase, MAX_CASES, useLessonFeedback } from './useLessonFeedback'

/**
 * /admin/lesson-feedback (T-158; admin only, D-131): what A1 matched for each voice note and what the teacher confirmed,
 * how often she changed it, and the cases as a file for the A1 eval. No transcript or name is ever stored (T-102).
 */
export function LessonFeedbackScreen() {
  const { t } = useTranslation()
  const id = useId()
  const [from, setFrom] = useState('')
  const feedback = useLessonFeedback(from)
  return (
    <AdminPage title={t('admin.lessonFeedback.title')}>
      <p className="text-body text-ink-muted">{t('admin.lessonFeedback.intro')}</p>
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
      <AdminQuery query={feedback}>{(data) => <Cases feedback={data} from={from} />}</AdminQuery>
    </AdminPage>
  )
}

function Cases({ feedback, from }: { feedback: LessonFeedback; from: string }) {
  const { t } = useTranslation()
  const classes = useAdminChildren()
  const { cases, lessons } = feedback
  if (cases.length === 0) {
    return <p className="text-body">{t('admin.lessonFeedback.none')}</p>
  }
  const usable = cases.filter((c) => c.inEval).length
  const classOf = (id: string) => classes.data?.classes.find((cls) => cls.id === id)

  return (
    <>
      <p className="text-body font-bold">
        {t('admin.lessonFeedback.changed', { n: cases.filter((c) => c.outcome !== 'accepted').length, count: cases.length })}
      </p>
      {cases.length === MAX_CASES && <p className="text-caption text-ink-muted">{t('admin.lessonFeedback.newest', { n: MAX_CASES })}</p>}
      <button type="button" disabled={usable === 0} onClick={() => save(feedback, from)} className="btn-secondary w-auto self-start">
        {t('admin.lessonFeedback.download', { count: usable })}
      </button>
      {usable < cases.length && (
        <p className="text-caption text-ink-muted">{t('admin.lessonFeedback.leftOut', { count: cases.length - usable })}</p>
      )}
      <ul className="flex flex-col divide-y divide-divider rounded-card border-[1.5px] border-edge bg-surface">
        {cases.map((item) => {
          const cls = classOf(item.classId)
          return <CaseRow key={item.id} item={item} lessons={lessons} classLabel={cls ? classLabel(cls) : ''} />
        })}
      </ul>
    </>
  )
}

/** Saves the file; nothing is fetched, so nothing can fail. */
function save({ cases }: LessonFeedback, from: string) {
  const href = URL.createObjectURL(new Blob([evalFile(cases)], { type: 'application/json' }))
  const link = document.createElement('a')
  link.href = href
  link.download = `a1-lesson-feedback${from && `-from-${from}`}.json`
  link.click()
  URL.revokeObjectURL(href)
}

function CaseRow({ item, lessons, classLabel }: { item: LessonFeedbackCase; lessons: LessonFeedback['lessons']; classLabel: string }) {
  const { t, i18n } = useTranslation()
  const name = (id: string) => (i18n.language === 'kn' ? lessons[id]?.nameKn : lessons[id]?.nameEn) ?? id
  const names = (ids: string[]) => (ids.length > 0 ? ids.map(name).join(', ') : t('admin.lessonFeedback.nothing'))
  const changed = item.outcome !== 'accepted'

  return (
    <li className="flex flex-col gap-1 p-3">
      <span className="text-caption text-ink-muted">
        {[shortDate(item.date, i18n.language), classLabel].filter(Boolean).join(' · ')}
      </span>
      <span className={`text-body font-bold ${changed ? 'text-error' : ''}`}>{t(`admin.lessonFeedback.outcome.${item.outcome}`)}</span>
      <dl className="flex flex-col gap-1">
        <div>
          <dt className="text-caption text-ink-muted">
            {t('admin.lessonFeedback.matched')}
            {item.confidence !== null && ` · ${t('admin.lessonFeedback.sure', { percent: Math.round(item.confidence * 100) })}`}
          </dt>
          <dd className="text-body">{names(item.matched)}</dd>
        </div>
        {changed && (
          <div>
            <dt className="text-caption text-ink-muted">{t('admin.lessonFeedback.confirmed')}</dt>
            <dd className="text-body">{names([item.expected, ...item.alsoAcceptable])}</dd>
          </div>
        )}
      </dl>
    </li>
  )
}
