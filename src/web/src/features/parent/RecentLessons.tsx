import { useEffect, useRef } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router'
import { Icon } from '../../components/Icon'
import { shortDate } from '../demo/demoText'
import { ParentHeader, PrimaryButton, StopControl } from './ParentParts'
import { useRecentLessons } from './useParentPage'

/** The quiet link to Recent lessons, above the stop link on every page that still opens. The step is kept for Back. */
export function RecentLink() {
  const { t } = useTranslation()
  const [params, setParams] = useSearchParams()
  return (
    <button
      type="button"
      onClick={() => setParams({ ...Object.fromEntries(params), view: 'recent' })}
      className="btn-link w-full justify-center"
    >
      <Icon name="list" size={16} />
      {t('parent.recent.title')}
    </button>
  )
}

/**
 * Recent lessons (T-183), `?view=recent` on any of the family's links: this child's messages whose links still open,
 * newest first, each with done or not done when it has a question. For a family who lost a message.
 */
export function RecentLessons({ token, teacherName, childName }: { token: string; teacherName: string; childName: string }) {
  const { t, i18n } = useTranslation()
  const [params, setParams] = useSearchParams()
  const heading = useRef<HTMLHeadingElement>(null)
  const recent = useRecentLessons(token)
  useEffect(() => heading.current?.focus(), [])

  const back = () => {
    const rest = Object.fromEntries(params)
    delete rest.view
    setParams(rest)
  }

  return (
    <>
      <ParentHeader
        title={t('parent.recent.title')}
        onBack={back}
        headingRef={heading}
        subtitle={t('parent.evening.title', { teacher: teacherName })}
      />
      <div className="flex flex-col gap-4 px-4 py-4">
        {recent.data ? (
          <ul className="flex flex-col gap-3">
            {recent.data.lessons.map((lesson) => (
              <li key={lesson.token}>
                <Link
                  to={`/p/${lesson.token}`}
                  aria-current={lesson.token === token ? 'page' : undefined}
                  className="card flex min-h-target items-center gap-3 p-[14px] text-ink"
                >
                  <span className="flex min-w-0 flex-1 flex-col">
                    <span className="text-body font-bold">{t(`parent.recent.kind.${lesson.kind}`)}</span>
                    <span className="text-caption text-ink-muted">
                      {lesson.kind === 'catchUp' || lesson.kind === 'weeklyStar'
                        ? t('parent.recent.week', { date: shortDate(lesson.date, i18n.language) })
                        : shortDate(lesson.date, i18n.language)}
                    </span>
                    {lesson.done !== null && (
                      <span className={`flex items-center gap-1 text-label ${lesson.done ? 'text-primary-strong' : 'text-ink-muted'}`}>
                        <Icon name={lesson.done ? 'checkCircle' : 'clock'} size={16} />
                        {t(lesson.done ? 'parent.recent.done' : 'parent.recent.notDone')}
                      </span>
                    )}
                  </span>
                  <Icon name="chevronRight" size={20} className="shrink-0" />
                </Link>
              </li>
            ))}
          </ul>
        ) : recent.isError ? (
          <div role="alert" className="flex flex-col gap-3 text-center">
            <p className="text-body-lg">{t('parent.recent.failed')}</p>
            <PrimaryButton onClick={() => void recent.refetch()}>{t('parent.retry')}</PrimaryButton>
          </div>
        ) : (
          <output className="block text-center text-body-lg">{t('parent.loading')}</output>
        )}
        <p className="text-caption text-ink-muted">{t('parent.recent.days')}</p>
        <StopControl token={token} childName={childName} />
      </div>
    </>
  )
}
