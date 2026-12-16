import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router'
import { NetworkError } from '../../api/client'
import { Icon } from '../../components/Icon'
import { useFocusOnMount } from '../../components/useFocusOnMount'
import { useAnnounce } from '../../components/useAnnounce'
import { useOnline } from '../../components/useOnline'
import { useClassId } from '../auth/useCurrentClass'
import { useCurriculum } from '../lessons/useLessons'
import { byActionNeeded } from './packageOrder'
import { duration, lessonNames } from './packageText'
import { StatusTag } from './StatusTag'
import { TodaysMessageTab } from './TodaysMessageTab'
import type { CatchUpPackage } from './types'
import { useApproveTogether, useGenerate, usePackages, useRegenerate } from './usePackages'
import { useTicks } from './useTicks'

const TABS = ['today', 'catchUps'] as const
type Tab = (typeof TABS)[number]

/**
 * T3 Approve (docs/design/T3-approve.md) with two tabs (T-89): **Today's message** (D-91, the default) and
 * **Catch-ups** (approved one at a time, or together once she has checked them, T-166). The tab is in the URL
 * (`?tab=catch-ups`), so coming back from a catch-up keeps it. Online only, with the D-68 states.
 */
export function ApproveScreen() {
  const { t } = useTranslation()
  const online = useOnline()
  const headingRef = useFocusOnMount<HTMLHeadingElement>()
  const classId = useClassId()
  const [params, setParams] = useSearchParams()
  const tab: Tab = params.get('tab') === 'catch-ups' ? 'catchUps' : 'today'
  const select = (next: Tab) => setParams(next === 'catchUps' ? { tab: 'catch-ups' } : {}, { replace: true })

  return (
    <section aria-labelledby="approve-title" className="flex flex-col gap-3">
      <h1 id="approve-title" ref={headingRef} tabIndex={-1} className="text-title">
        {t('approve.title')}
      </h1>

      {!online && (
        <output className="flex items-start gap-2 rounded-card border-[1.5px] border-edge border-l-4 border-l-warning bg-surface p-3">
          <Icon name="cloudOff" size={18} className="mt-1 shrink-0 text-warning" />
          <span className="text-body text-ink">{t('offline.noNetwork')}</span>
        </output>
      )}

      <div role="tablist" aria-label={t('approve.tabs')} className="flex gap-2">
        {TABS.map((name) => (
          <button
            key={name}
            type="button"
            role="tab"
            id={`approve-tab-${name}`}
            aria-selected={tab === name}
            aria-controls={`approve-panel-${name}`}
            tabIndex={tab === name ? 0 : -1}
            onClick={() => select(name)}
            onKeyDown={(e) => {
              if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
                const next = TABS[(TABS.indexOf(name) + 1) % TABS.length] ?? name
                select(next)
                document.getElementById(`approve-tab-${next}`)?.focus()
              }
            }}
            className={`min-h-target min-w-0 flex-1 rounded-button border-2 px-2 text-label font-bold [overflow-wrap:anywhere] ${
              tab === name ? 'border-primary bg-primary text-on-primary' : 'border-border bg-surface text-ink'
            }`}
          >
            {t(`approve.tab.${name}`)}
          </button>
        ))}
      </div>

      <div role="tabpanel" id={`approve-panel-${tab}`} aria-labelledby={`approve-tab-${tab}`} className="flex flex-col gap-3">
        {tab === 'today' ? <TodaysMessageTab classId={classId} /> : <CatchUpsTab classId={classId} />}
      </div>
    </section>
  )
}

/** The week's catch-ups: one card per catch-up (targets × language), not per child. */
function CatchUpsTab({ classId }: { classId: string }) {
  const { t, i18n } = useTranslation()
  const week = usePackages(classId)
  const generate = useGenerate(classId)
  const chapters = useCurriculum().data?.chapters ?? []
  const { isTicked } = useTicks(classId)
  const packages = week.data?.packages ?? []
  const done = packages.filter((p) => p.status === 'approved' || p.status === 'sent')
  const allDone = packages.length > 0 && done.length === packages.length
  // In the demo Approve sends at once (D-94), so every one may already be sent.
  const allSent = allDone && done.every((p) => p.status === 'sent')
  // Counted by the API: families with consent who haven't stopped (sent ones, or those it goes to after 6 pm).
  const families = done.reduce((sum, p) => sum + (p.status === 'sent' ? p.familiesSent : p.familiesReachable), 0)

  return (
    <>
      <p className="text-body text-ink-muted">{t('approve.intro')}</p>

      {week.isPending && classId !== '' && (
        <>
          <div aria-hidden="true" className="h-24 rounded-button border-2 border-border bg-surface" />
          <div aria-hidden="true" className="h-24 rounded-button border-2 border-border bg-surface" />
        </>
      )}

      {week.isError && !week.data && (
        <div role="alert" className="rounded-card border-[1.5px] border-edge border-l-4 border-l-error bg-error-bg p-4">
          <p className="text-body">{t('app.loadError')}</p>
          <button
            type="button"
            onClick={() => void week.refetch()}
            className="mt-3 min-h-target w-full rounded-button border-2 border-border bg-surface text-label"
          >
            {t('common.tryAgain')}
          </button>
        </div>
      )}

      {allDone && (
        <output className="rounded-card border-[1.5px] border-edge border-l-4 border-l-primary bg-surface p-3 text-body">
          {t(allSent ? 'approve.allSent' : 'approve.allDone', { n: packages.length, families, count: families })}
        </output>
      )}

      {week.data && packages.length === 0 && (
        <div className="flex flex-col gap-3 rounded-card border-[1.5px] border-edge bg-surface p-[14px]">
          <p className="text-body">{t('approve.empty')}</p>
          <GenerateButton primary pending={generate.isPending} onClick={() => generate.mutate()} />
        </div>
      )}

      {packages.length > 0 && (
        <ul className="flex flex-col gap-3">
          {/* By action needed (T-100): what she must check, then failed (Try again), then the rest. */}
          {byActionNeeded(packages).map((p) => (
            <li key={p.id}>
              <PackageCard classId={classId} pkg={p} checked={isTicked(p)} lessons={lessonNames(chapters, p.targetCompetencyIds, i18n.language)} />
            </li>
          ))}
        </ul>
      )}

      {packages.length > 0 && <ApproveChecked classId={classId} packages={packages} checked={packages.filter(isTicked)} />}

      {packages.length > 0 && (
        <GenerateButton pending={generate.isPending} onClick={() => generate.mutate()} />
      )}

      {generate.isError && (
        <p role="alert" className="flex items-start gap-2 text-caption text-error">
          <Icon name="alert" size={18} className="mt-0.5 shrink-0" />
          {generate.error instanceof NetworkError ? t('offline.noNetwork') : t('approve.generateError')}
        </p>
      )}
    </>
  )
}

function GenerateButton({ primary = false, pending, onClick }: { primary?: boolean; pending: boolean; onClick: () => void }) {
  const { t } = useTranslation()
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={pending}
      className={
        primary
          ? 'min-h-target-primary w-full rounded-button bg-primary font-extrabold text-label text-on-primary disabled:opacity-70'
          : 'min-h-target w-full text-label text-primary-strong disabled:opacity-70'
      }
    >
      {primary ? t('approve.generate') : t('approve.checkNew')}
    </button>
  )
}

/**
 * "Approve the N you checked" (T-166, D-28, D-57): the catch-ups that are ready and ticked at their current version, with
 * no extra confirm. They go after 6 pm, so each can still be withdrawn. One that changed meanwhile is named with what to do.
 */
function ApproveChecked({ classId, packages, checked }: { classId: string; packages: CatchUpPackage[]; checked: CatchUpPackage[] }) {
  const { t } = useTranslation()
  const announce = useAnnounce()
  const approve = useApproveTogether(classId)
  const left = packages.filter((p) => p.status === 'ready').length - checked.length
  const needsReview = packages.some((p) => p.status === 'needsReview')
  const done = approve.data?.results.filter((r) => r.result === 'approved').length ?? 0
  const refused = approve.data?.results.filter((r) => r.result !== 'approved') ?? []

  return (
    <div className="flex flex-col gap-2">
      {done > 0 && (
        <output className="rounded-card border-[1.5px] border-edge border-l-4 border-l-primary bg-surface p-3 text-body">
          {t('approve.bulk.done', { count: done })}
        </output>
      )}
      {refused.length > 0 && (
        <div role="alert" className="rounded-card border-[1.5px] border-edge border-l-4 border-l-error bg-error-bg p-3 text-body">
          <p className="font-bold">{t('approve.bulk.refused', { count: refused.length })}</p>
          <ul className="mt-1 list-disc pl-5">
            {refused.map(({ packageId, result }) => {
              const pkg = packages.find((p) => p.id === packageId)
              return (
                <li key={packageId}>
                  {pkg && `${t('approve.card.heading', { language: t(`approve.in.${pkg.language}`), count: pkg.children.length })}: `}
                  {t(`approve.bulk.${result}`)}
                </li>
              )
            })}
          </ul>
        </div>
      )}
      {approve.isError && (
        <p role="alert" className="flex items-start gap-2 text-caption text-error">
          <Icon name="alert" size={18} className="mt-0.5 shrink-0" />
          {approve.error instanceof NetworkError ? t('offline.noNetwork') : t('approve.pkg.error')}
        </p>
      )}
      {(checked.length > 0 || left > 0) && (
        <>
          <button
            type="button"
            disabled={checked.length === 0 || approve.isPending}
            onClick={() =>
              approve.mutate(checked, {
                onSuccess: ({ results }) => {
                  const count = results.filter((r) => r.result === 'approved').length
                  // Those refused are in the alert, which is read out by itself.
                  if (count > 0) {
                    announce(t('approve.bulk.done', { count }))
                  }
                },
              })
            }
            className="min-h-target-primary w-full rounded-button bg-primary font-extrabold text-label text-on-primary disabled:opacity-50"
          >
            {t('approve.bulk.button', { n: checked.length })}
          </button>
          <p className="text-caption text-ink-muted">
            {checked.length === 0
              ? t('approve.bulk.hintTick')
              : [t('approve.card.goesAt') + '.', left > 0 && t('approve.bulk.left', { count: left }), needsReview && t('approve.bulk.hintReview')]
                  .filter(Boolean)
                  .join(' ')}
          </p>
        </>
      )}
    </div>
  )
}

function PackageCard({ classId, pkg, checked, lessons }: { classId: string; pkg: CatchUpPackage; checked: boolean; lessons: string[] }) {
  const { t } = useTranslation()
  const heading = t('approve.card.heading', { language: t(`approve.in.${pkg.language}`), count: pkg.children.length })
  const names = pkg.children.map((c) => c.firstName).join(', ')
  const meta = [lessons.join(' + '), pkg.audio && pkg.status !== 'failed' ? duration(pkg.audio.totalSeconds) : null]
    .filter(Boolean)
    .join(' · ')
  const link = (
    <Link
      to={`/approve/${pkg.id}`}
      className="flex items-center gap-3 rounded-card border-[1.5px] border-edge bg-surface p-[14px]"
    >
      <span className="flex min-w-0 flex-1 flex-col gap-1">
        {/* No aria-label: the link is named by what it shows (WCAG 2.5.3). The spaces keep the pieces apart in that name. */}
        <span id={`card-${pkg.id}`} className="text-label">
          {heading}
        </span>{' '}
        <span className="text-body">{names}</span>{' '}
        <span className="text-caption text-ink-muted">{meta}</span>{' '}
        <span className="mt-1 flex flex-wrap items-center gap-2">
          <StatusTag status={pkg.status} />{' '}
          {checked && (
            <span className="inline-flex items-center gap-1 text-caption font-bold text-primary-strong">
              <Icon name="check" size={16} />
              {t('approve.card.checked')}
            </span>
          )}
          {pkg.status === 'approved' && <span className="text-caption text-ink-muted">{t('approve.card.goesAt')}</span>}
        </span>
      </span>
      <Icon name="chevronRight" size={20} className="shrink-0 text-ink-muted" />
    </Link>
  )

  return pkg.status === 'failed' ? (
    <div className="flex flex-col gap-2">
      {link}
      <TryAgain classId={classId} id={pkg.id} />
    </div>
  ) : (
    link
  )
}

/**
 * Try again on a failed card (T-100), as on the catch-up itself: a new version is written in the background and the card
 * shows Generating…. Secondary: the screen's one primary stays where it is (T-96). Described by the card's heading, so
 * several failed cards' buttons can be told apart.
 */
function TryAgain({ classId, id }: { classId: string; id: string }) {
  const { t } = useTranslation()
  const regenerate = useRegenerate(classId)
  return (
    <>
      <button
        type="button"
        disabled={regenerate.isPending}
        aria-describedby={`card-${id}`}
        onClick={() => regenerate.mutate({ id, hint: null })}
        className="btn-secondary disabled:opacity-70"
      >
        {t('common.tryAgain')}
      </button>
      {regenerate.isError && (
        <p role="alert" className="flex items-start gap-2 text-caption text-error">
          <Icon name="alert" size={18} className="mt-0.5 shrink-0" />
          {regenerate.error instanceof NetworkError ? t('offline.noNetwork') : t('approve.pkg.error')}
        </p>
      )}
    </>
  )
}
