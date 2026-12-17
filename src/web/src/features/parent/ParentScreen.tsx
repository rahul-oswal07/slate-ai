import { useEffect, useMemo, useRef, type ReactNode } from 'react'
import { I18nextProvider, useTranslation } from 'react-i18next'
import { useLocation, useNavigate, useParams, useSearchParams } from 'react-router'
import { ApiError } from '../../api/client'
import { AnnouncerProvider } from '../../components/Announcer'
import { Icon } from '../../components/Icon'
import { ActivityStep } from './ActivityStep'
import { AnswerStep } from './AnswerStep'
import { DoneStep } from './DoneStep'
import { EveningView } from './EveningView'
import { HelpControl } from './HelpControl'
import { ListenStep } from './ListenStep'
import { AiLabel, HomeworkCard, ParentHeader, PrimaryButton, StepDots, StopControl, StoppedView } from './ParentParts'
import type { ParentCatchUp, ParentExpired } from './types'
import { cleanToken } from './parentToken'
import { RecentLessons, RecentLink } from './RecentLessons'
import { useParentPage, useWaiting } from './useParentPage'
import { WeeklyStarPages } from './WeeklyStarPages'

/**
 * The family's page in their home language, without changing the language saved on this phone: a shared phone or
 * the demo's two screens may also have the teacher's app open. A cloned i18n instance has no "languageChanged"
 * listener, so nothing is written to localStorage.
 */
function ParentFrame({ language, children }: { language: string; children: ReactNode }) {
  const { i18n } = useTranslation()
  const scoped = useMemo(() => i18n.cloneInstance({ lng: language }), [i18n, language])
  useEffect(() => {
    const before = document.documentElement.lang
    document.documentElement.lang = language
    return () => {
      document.documentElement.lang = before
    }
  }, [language])
  return (
    <I18nextProvider i18n={scoped}>
      <AnnouncerProvider>
        <div lang={language} className="min-h-dvh font-sans text-ink">
          <main id="main" className="mx-auto max-w-md">
            {children}
          </main>
        </div>
      </AnnouncerProvider>
    </I18nextProvider>
  )
}

/** P1–P4 at /p/:token (FR-10). No sign-in: the token is the key. */
export function ParentScreen() {
  const { token: raw = '' } = useParams()
  // Links from the approved templates carry a stray "{{1}}" before the token (T-104): read past it, and clean the address.
  const token = cleanToken(raw)
  const navigate = useNavigate()
  const { search: query } = useLocation()
  const [search] = useSearchParams()
  useEffect(() => {
    if (token !== raw && token !== '') {
      void navigate({ pathname: `/p/${token}`, search: query }, { replace: true })
    }
  }, [token, raw, query, navigate])
  const { i18n } = useTranslation()
  const page = useParentPage(token)
  const waiting = useWaiting(token, page.data?.fromPhone === true, page.refetch)
  const error = page.error instanceof ApiError ? page.error : null
  const expired = error?.status === 410 && isExpired(error.body) ? error.body : null
  const language = page.data?.language ?? expired?.language ?? i18n.language

  return (
    <ParentFrame language={language}>
      {page.data && <KeptLine fromPhone={page.data.fromPhone === true} waiting={waiting > 0} />}
      {page.data && !page.data.stopped && search.get('view') === 'recent' ? (
        <RecentLessons token={token} teacherName={page.data.teacherName} childName={page.data.childName} />
      ) : page.data?.kind === 'catchUp' ? (
        page.data.stopped ? (
          <StoppedView token={token} childName={page.data.childName} />
        ) : (
          <CatchUpPages token={token} page={page.data} />
        )
      ) : page.data?.kind === 'evening' ? (
        <EveningView token={token} message={page.data} />
      ) : page.data?.kind === 'weeklyStar' ? (
        page.data.stopped ? (
          <StoppedView token={token} childName={page.data.childName} />
        ) : (
          <WeeklyStarPages token={token} page={page.data} />
        )
      ) : expired ? (
        <ExpiredView token={token} expired={expired} />
      ) : page.isPending ? (
        <Message status text="parent.loading" />
      ) : error?.status === 404 ? (
        <Message text="parent.notFound" />
      ) : (
        <Message text="parent.offline" onRetry={() => void page.refetch()} />
      )}
    </ParentFrame>
  )
}

/** No network: the page is the one kept on the phone, and answers wait (T-179). */
function KeptLine({ fromPhone, waiting }: { fromPhone: boolean; waiting: boolean }) {
  const { t } = useTranslation()
  if (!fromPhone && !waiting) {
    return null
  }
  return (
    <output className="mx-4 mt-3 flex flex-col gap-1 border-l-4 border-l-warning bg-surface p-3 text-body text-ink">
      {fromPhone && <span>{t('parent.kept.page')}</span>}
      {waiting && <span>{t('parent.kept.waiting')}</span>}
    </output>
  )
}

function isExpired(body: unknown): body is ParentExpired {
  return typeof body === 'object' && body !== null && 'teacherName' in body && 'language' in body
}

function CatchUpPages({ token, page }: { token: string; page: ParentCatchUp }) {
  const { t } = useTranslation()
  const [params, setParams] = useSearchParams()
  const headingRef = useRef<HTMLHeadingElement>(null)
  const requested = Number(params.get('step'))
  // A reopened link starts at Listen again (T-116); the answer page then shows open or locked (D-108).
  const step = [1, 2, 3, 4].includes(requested) ? requested : 1

  useEffect(() => {
    headingRef.current?.focus()
  }, [step])

  const go = (next: number) => setParams({ step: String(next) })
  const back = step === 1 ? undefined : () => go(step - 1)
  const titles: Record<number, string> = {
    1: t('parent.title', { child: page.childName }),
    2: t('parent.activity.title'),
    3: t('parent.answer.title'),
    4: t('parent.done.title', { teacher: page.teacherName }),
  }

  return (
    <>
      <ParentHeader
        title={titles[step] ?? ''}
        accent={step === 1 ? page.childName : undefined}
        onBack={back}
        headingRef={headingRef}
        subtitle={t('parent.evening.title', { teacher: page.teacherName })}
      />
      <div className="flex flex-col gap-4 px-4 py-4">
        <StepDots step={step} />
        {step < 4 && <AiLabel teacher={page.teacherName} />}
        {step === 1 && <ListenStep page={page} onNext={() => go(2)} />}
        {step === 2 && <ActivityStep page={page} onNext={() => go(3)} />}
        {step === 3 && <AnswerStep token={token} page={page} onNext={() => go(4)} />}
        {step === 4 && <DoneStep token={token} page={page} />}
        <RecentLink />
        {step < 4 && <HelpControl token={token} teacherName={page.teacherName} choice={page.help} />}
        <StopControl token={token} childName={page.childName} />
      </div>
    </>
  )
}

/** "This link is old" (P1): no dead end; the homework still shows and the stop link still works. */
function ExpiredView({ token, expired }: { token: string; expired: ParentExpired }) {
  const { t } = useTranslation()
  const headingRef = useRef<HTMLHeadingElement>(null)
  useEffect(() => headingRef.current?.focus(), [])
  return (
    <div className="flex flex-col gap-4 px-4 py-8">
      <section className="card flex flex-col items-center gap-3 py-8 text-center">
        <Icon name="clock" size={56} className="text-ink-muted" />
        <h1 ref={headingRef} tabIndex={-1} className="text-display">
          {t('parent.expired.title')}
        </h1>
        <p className="text-body-lg">{t('parent.expired.body', { teacher: expired.teacherName })}</p>
      </section>
      {expired.homework && <HomeworkCard homework={expired.homework} teacher={expired.teacherName} />}
      <StopControl token={token} childName={expired.childName} />
    </div>
  )
}

function Message({ text, status, onRetry }: { text: string; status?: boolean; onRetry?: () => void }) {
  const { t } = useTranslation()
  return (
    <div className="flex flex-col gap-4 px-4 py-10 text-center">
      {status ? <output className="block text-body-lg">{t(text)}</output> : <p className="text-body-lg">{t(text)}</p>}
      {onRetry && <PrimaryButton onClick={onRetry}>{t('parent.retry')}</PrimaryButton>}
    </div>
  )
}
