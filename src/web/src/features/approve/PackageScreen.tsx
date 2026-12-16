import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useParams } from 'react-router'
import { ApiError, NetworkError } from '../../api/client'
import { Icon } from '../../components/Icon'
import { useAnnounce } from '../../components/useAnnounce'
import { useFocusOnMount } from '../../components/useFocusOnMount'
import { useClassId } from '../auth/useCurrentClass'
import { formatSchoolTime } from '../today/schoolTime'
import { useCurriculum } from '../lessons/useLessons'
import { lessonNames } from './packageText'
import { CatchUpSections } from './CatchUpSections'
import { StatusTag } from './StatusTag'
import type { CatchUpPackage, CompressionItem } from './types'
import { useApprove, usePackages, useRegenerate, useWithdraw } from './usePackages'

/**
 * T3 Approve, detail: the same sections and editing as today's message (T-103: concept with the player and the Kannada
 * summary, activity, video, picture question, her note), "Why this", tick, Approve (bound to the script version she
 * ticked: a new version, from Simpler / Shorter or her own edit, clears the tick). Needs review blocks Approve and says
 * why in numbers. Until it is sent she can withdraw her approval (T-167, D-37). Bulk approve is roadmap (D-70).
 */
export function PackageScreen() {
  const { id = '' } = useParams()
  const { t } = useTranslation()
  const headingRef = useFocusOnMount<HTMLHeadingElement>()
  const classId = useClassId()
  const week = usePackages(classId)
  const pkg = week.data?.packages.find((p) => p.id === id)

  return (
    <section aria-labelledby="pkg-title" className="flex flex-col gap-3 pb-4">
      <Link to="/approve?tab=catch-ups" className="flex min-h-target w-fit items-center text-label text-primary-strong">
        ‹ {t('common.back')}
      </Link>
      <h1 id="pkg-title" ref={headingRef} tabIndex={-1} className="text-title">
        {t('approve.pkg.title')}
      </h1>
      {week.isPending && <div aria-hidden="true" className="h-40 rounded-button border-2 border-border bg-surface" />}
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
      {week.data && !pkg && <p className="text-body">{t('approve.pkg.missing')}</p>}
      {pkg && <PackageDetail pkg={pkg} classId={classId} />}
    </section>
  )
}

function PackageDetail({ pkg, classId }: { pkg: CatchUpPackage; classId: string }) {
  const { t, i18n } = useTranslation()
  const announce = useAnnounce()
  const approve = useApprove(classId)
  const regenerate = useRegenerate(classId)
  const withdraw = useWithdraw(classId)
  const chapters = useCurriculum().data?.chapters ?? []
  // The tick belongs to the version she read: a new version (Simpler / Shorter) clears it (T3, D-09).
  const [tickedVersion, setTickedVersion] = useState<number | null>(null)
  const ticked = tickedVersion === pkg.scriptVersion
  const previous = useRef(pkg.status)

  useEffect(() => {
    if (previous.current === 'generating' && pkg.status !== 'generating') {
      announce(t('approve.announce.regenReady'))
    }
    previous.current = pkg.status
  }, [pkg.status, announce, t])

  const lessons = lessonNames(chapters, pkg.targetCompetencyIds, i18n.language)
  const busy = pkg.status === 'generating' || approve.isPending || regenerate.isPending
  const failedChecks = pkg.review?.checks.filter((c) => !c.passed) ?? []
  const tooLong = failedChecks.some((c) => c.name === 'audio' || c.name === 'length')
  const error = approve.error ?? regenerate.error

  function startRegenerate(hint: 'simpler' | 'shorter' | null) {
    setTickedVersion(null)
    announce(t('approve.announce.regenStarted'))
    regenerate.mutate({ id: pkg.id, hint })
  }

  // T-117: "Approve and send now" sends it to the families at once (it comes back sent); the second button leaves it for 6 pm.
  function approveThis(send: boolean) {
    approve.mutate(
      { id: pkg.id, scriptVersion: pkg.scriptVersion, send },
      { onSuccess: (updated) => announce(t(updated.status === 'sent' ? 'approve.announce.sent' : 'approve.announce.approved')) },
    )
  }

  // Her tick goes with the approval: the version is the same, but she ticks again before approving (guardrail 3).
  function withdrawThis() {
    setTickedVersion(null)
    withdraw.mutate(pkg.id, { onSuccess: () => announce(t('approve.announce.withdrawn')) })
  }

  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <StatusTag status={pkg.status} />
        {pkg.status !== 'failed' && <AiLabel />}
      </div>
      <div>
        <h2 className="text-label">
          {/* "In Hindi · 1 child", as on the list card (T-100). */}
          {t('approve.card.heading', { language: t(`approve.in.${pkg.language}`), count: pkg.children.length })}
        </h2>
        <p className="text-body font-bold">{pkg.children.map((c) => c.firstName).join(', ')}</p>
        <p className="text-caption text-ink-muted">{lessons.join(' + ')}</p>
        <p className="text-caption text-ink-muted">
          {t('todays.version', { n: pkg.scriptVersion })}
          {pkg.edited && ` · ${t('approve.sections.edited')}`}
        </p>
      </div>

      {pkg.status === 'failed' && (
        <>
          <div role="alert" className="rounded-card border-[1.5px] border-edge border-l-4 border-l-error bg-error-bg p-[14px] text-body">
            {t('approve.pkg.failed')}
          </div>
          <ErrorLine error={error} />
          <button
            type="button"
            disabled={busy}
            onClick={() => startRegenerate(null)}
            className="min-h-target-primary w-full rounded-button bg-primary font-extrabold text-label text-on-primary disabled:opacity-70"
          >
            {t('common.tryAgain')}
          </button>
        </>
      )}

      {pkg.status === 'generating' && (
        <output className="flex items-start gap-2 rounded-card border-[1.5px] border-edge border-l-4 border-l-warning bg-surface p-[14px] text-body">
          <Icon name="clock" size={20} className="mt-0.5 shrink-0 text-warning" />
          {/* After her own script (T-103) only the voice is made again. */}
          {t(pkg.edited ? 'approve.sections.voicing' : 'approve.pkg.regenerating')}
        </output>
      )}

      {pkg.status === 'needsReview' && (
        <div className="rounded-card border-[1.5px] border-edge border-l-4 border-l-error bg-error-bg p-[14px]">
          <p className="text-body font-bold">{t('approve.pkg.reviewTitle')}</p>
          <ul className="mt-1 list-disc pl-5 text-body">
            {failedChecks.map((c) => (
              <li key={c.name}>{c.detail}</li>
            ))}
          </ul>
          <p className="mt-2 text-caption">{t('approve.pkg.cannotApprove')}</p>
        </div>
      )}

      {pkg.status === 'approved' && (
        <>
          <output className="rounded-card border-[1.5px] border-edge border-l-4 border-l-primary bg-surface p-[14px] text-body">
            {t('approve.pkg.approved')}
          </output>
          <button type="button" disabled={withdraw.isPending} onClick={withdrawThis} className="btn-secondary">
            {t('approve.pkg.withdraw')}
          </button>
        </>
      )}
      {/* Also when it was sent meanwhile: the screen then shows it as sent, and this says why. */}
      {(pkg.status === 'approved' || pkg.status === 'sent') && <ErrorLine error={withdraw.error} />}

      {pkg.status === 'sent' && pkg.sentAt && (
        <output className="flex items-start gap-2 rounded-card border-[1.5px] border-edge border-l-4 border-l-primary bg-surface p-[14px] text-body">
          <Icon name="send" size={20} className="mt-0.5 shrink-0 text-primary-strong" />
          {t('approve.pkg.sent', { time: formatSchoolTime(pkg.sentAt, i18n.language), count: pkg.familiesSent })}
        </output>
      )}

      {/* The same sections and editing as today's message (T-103): she changes the words while it is ready or needs review. */}
      {pkg.status !== 'failed' && (
        <CatchUpSections pkg={pkg} classId={classId} canChange={(pkg.status === 'ready' || pkg.status === 'needsReview') && !busy} />
      )}

      {pkg.status !== 'failed' && <WhyThis pkg={pkg} />}

      {pkg.status === 'ready' && (
        <div className="flex flex-col gap-2 border-t border-divider pt-3">
          <label className="flex min-h-target items-center gap-3 text-body">
            <input
              type="checkbox"
              className="size-6 accent-primary"
              checked={ticked}
              disabled={busy}
              onChange={(e) => setTickedVersion(e.target.checked ? pkg.scriptVersion : null)}
            />
            {t('approve.pkg.tick')}
          </label>
          <ErrorLine error={error} />
          {!ticked && <p className="text-caption text-ink-muted">{t('approve.pkg.approveHint')}</p>}
          <button
            type="button"
            disabled={!ticked || busy}
            onClick={() => approveThis(true)}
            className="min-h-target-primary w-full rounded-button bg-primary font-extrabold text-label text-on-primary disabled:opacity-50"
          >
            {t('approve.pkg.approve')}
          </button>
          <button type="button" disabled={!ticked || busy} onClick={() => approveThis(false)} className="btn-secondary">
            {t('approve.pkg.approveLater')}
          </button>
          <RegenerateButtons busy={busy} onRegenerate={startRegenerate} />
        </div>
      )}

      {pkg.status === 'needsReview' && (
        <div className="flex flex-col gap-2">
          <ErrorLine error={error} />
          {tooLong ? (
            <>
              <button
                type="button"
                disabled={busy}
                onClick={() => startRegenerate('shorter')}
                className="min-h-target-primary w-full rounded-button bg-primary font-extrabold text-label text-on-primary disabled:opacity-70"
              >
                {t('approve.pkg.makeShorter')}
              </button>
              <button
                type="button"
                disabled={busy}
                onClick={() => startRegenerate('simpler')}
                className="min-h-target w-full text-label text-primary-strong disabled:opacity-70"
              >
                {t('approve.pkg.simpler')}
              </button>
            </>
          ) : (
            <RegenerateButtons busy={busy} onRegenerate={startRegenerate} />
          )}
        </div>
      )}
    </>
  )
}

function RegenerateButtons({ busy, onRegenerate }: { busy: boolean; onRegenerate: (hint: 'simpler' | 'shorter') => void }) {
  const { t } = useTranslation()
  return (
    <div className="grid grid-cols-2 gap-2">
      <button
        type="button"
        disabled={busy}
        onClick={() => onRegenerate('simpler')}
        className="min-h-target rounded-button border-2 border-border bg-surface text-label disabled:opacity-70"
      >
        {t('approve.pkg.simpler')}
      </button>
      <button
        type="button"
        disabled={busy}
        onClick={() => onRegenerate('shorter')}
        className="min-h-target rounded-button border-2 border-border bg-surface text-label disabled:opacity-70"
      >
        {t('approve.pkg.shorter')}
      </button>
    </div>
  )
}

/**
 * "Why this": each lesson kept or left out, with A2's reason, or code's wording when the rule chose (T3: never shown as AI).
 * A2 writes each reason in English and Kannada (D-76): the Kannada app shows the Kannada one, falling back to English.
 */
function WhyThis({ pkg }: { pkg: CatchUpPackage }) {
  const { t, i18n } = useTranslation()
  const chapters = useCurriculum().data?.chapters ?? []
  const kannada = i18n.language === 'kn'
  const reasons = new Map<string, { text: string; lang?: string }>()
  const kept = new Set(pkg.targetCompetencyIds)
  const dropped: string[] = []
  for (const child of pkg.children) {
    const fromAi = child.rationale.source === 'ai'
    for (const item of [...child.rationale.targets, ...child.rationale.dropped] as CompressionItem[]) {
      const text = kannada && item.reasonKn ? item.reasonKn : item.reason
      if (fromAi && text && !reasons.has(item.id)) {
        reasons.set(item.id, { text, lang: text === item.reasonKn ? 'kn' : 'en' })
      }
      if (!kept.has(item.id) && !dropped.includes(item.id)) {
        dropped.push(item.id)
      }
    }
  }
  const rows = [...pkg.targetCompetencyIds.map((id) => ({ id, kept: true })), ...dropped.map((id) => ({ id, kept: false }))]

  return (
    <div className="rounded-card border-[1.5px] border-edge bg-surface p-[14px]">
      <h2 className="text-label">{t('approve.pkg.why')}</h2>
      <ul className="mt-2 flex flex-col gap-2">
        {rows.map((row) => (
          <li key={row.id} className={`flex items-start gap-2 text-body ${row.kept ? '' : 'text-ink-muted'}`}>
            <Icon name={row.kept ? 'check' : 'x'} size={18} className="mt-1 shrink-0" />
            <span>
              <span className="font-bold">{lessonNames(chapters, [row.id], i18n.language)[0]}</span>
              <span className="sr-only"> ({row.kept ? t('approve.why.keptLabel') : t('approve.why.droppedLabel')})</span>
              {': '}
              <WhyReason reason={reasons.get(row.id)} fallback={row.kept ? t('approve.why.kept') : t('approve.why.dropped')} />
            </span>
          </li>
        ))}
      </ul>
    </div>
  )
}

function WhyReason({ reason, fallback }: { reason?: { text: string; lang?: string }; fallback: string }) {
  return reason ? <span lang={reason.lang}>{reason.text}</span> : <>{fallback}</>
}

function ErrorLine({ error }: { error: Error | null }) {
  const { t } = useTranslation()
  if (!error) {
    return null
  }
  const text =
    error instanceof NetworkError
      ? t('approve.pkg.offline')
      : error instanceof ApiError && error.status === 409
        ? t('common.conflict')
        : t('approve.pkg.error')
  return (
    <p role="alert" className="flex items-start gap-2 text-caption text-error">
      <Icon name="alert" size={18} className="mt-0.5 shrink-0" />
      {text}
    </p>
  )
}

function AiLabel() {
  const { t } = useTranslation()
  return (
    <span className="inline-flex items-center gap-1 rounded-pill bg-panel px-3 py-0.5 text-caption text-primary-strong">
      <Icon name="bot" size={14} />
      {t('ai.label')}
    </span>
  )
}
