import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { AccentTitle } from '../../components/AccentWord'
import { Icon, type IconName } from '../../components/Icon'
import { useAnnounce } from '../../components/useAnnounce'
import { HelpControl } from './HelpControl'
import { ParentHeader, PrimaryButton, StopControl } from './ParentParts'
import { REASON_CATEGORIES, type ParentEvening, type ReasonCategory } from './types'
import { useReason } from './useParentPage'

const ICONS: Record<ReasonCategory, IconName> = {
  unwell: 'thermometer',
  travelOrWork: 'bus',
  festival: 'flame',
  neededAtHome: 'house',
  other: 'messageCircle',
}

/**
 * "Is everything OK?" (FR-21, D-23): five picture buttons, Send, Skip. Optional and caring: no symptoms asked, only
 * the category is stored, only the teacher sees it. Skip sends nothing. Online only (D-70); a failed send keeps the
 * choice and offers Try again. Voice note and A7 are cut (D-63).
 */
/** `onBack`: the header's Back (today's message pages go back a step, T-91); otherwise the same as `onDone`. */
export function ReasonView({
  token,
  message,
  onDone,
  onBack = onDone,
}: {
  token: string
  message: ParentEvening
  onDone: () => void
  onBack?: () => void
}) {
  const { t, i18n } = useTranslation()
  const announce = useAnnounce()
  const reason = useReason(token)
  const [chosen, setChosen] = useState<ReasonCategory | null>(message.reason)
  const [sent, setSent] = useState(false)
  const headingRef = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    headingRef.current?.focus()
  }, [sent])

  if (sent) {
    return (
      <section aria-labelledby="reason-thanks" className="flex flex-col items-center gap-4 px-4 py-10 text-center">
        <Icon name="checkCircle" size={56} className="text-primary-strong" />
        <h1 id="reason-thanks" ref={headingRef} tabIndex={-1} className="text-display">
          {t('parent.reason.thanks')}
        </h1>
        <p className="text-body-lg">{t('parent.reason.private', { teacher: message.teacherName })}</p>
        <PrimaryButton onClick={onDone}>{t('parent.reason.ok')}</PrimaryButton>
      </section>
    )
  }

  const sending = reason.isPending
  function send() {
    if (chosen === null) {
      return
    }
    reason.mutate(chosen, {
      onSuccess: ({ waiting }) => {
        announce(t(waiting ? 'parent.kept.waiting' : 'parent.announce.reasonSent'))
        setSent(true)
      },
    })
  }

  return (
    <>
      <ParentHeader
        title={t('parent.reason.stepTitle')}
        onBack={onBack}
        headingRef={headingRef}
        subtitle={t('parent.evening.title', { teacher: message.teacherName })}
      />
      <div className="flex flex-col gap-4 px-4 pt-4">
        <p id="reason-question" className="text-display font-extrabold">
          {/* The handwritten accent is Latin only (D-77): "OK?" in English, nothing in Kannada, Telugu or Tamil. */}
          <AccentTitle title={t('parent.reason.question', { child: message.childName })} accent={i18n.language === 'en' ? 'OK?' : undefined} />
        </p>
        <fieldset aria-labelledby="reason-question" disabled={sending}>
          <legend className="sr-only">{t('parent.reason.options')}</legend>
          <div className="grid grid-cols-2 gap-3">
            {REASON_CATEGORIES.map((category) => {
              const picked = category === chosen
              return (
                <button
                  key={category}
                  type="button"
                  aria-pressed={picked}
                  onClick={() => {
                    reason.reset()
                    setChosen(category)
                  }}
                  className={`relative flex min-h-target-picture flex-col items-center justify-center gap-2 rounded-card p-3 text-center text-label font-bold text-ink focus-visible:outline-offset-[-4px] disabled:opacity-60 ${
                    picked ? 'border-[3px] border-primary bg-panel' : 'border-2 border-border bg-surface'
                  }`}
                >
                  <span
                    aria-hidden="true"
                    className={`flex size-[52px] items-center justify-center rounded-full ${picked ? 'bg-accent text-on-accent' : 'bg-panel text-ink'}`}
                  >
                    <Icon name={ICONS[category]} size={28} />
                  </span>
                  {t(`parent.reason.category.${category}`)}
                  {picked && (
                    <span
                      aria-hidden="true"
                      className="pop-in absolute right-2 top-2 flex size-[26px] items-center justify-center rounded-full bg-primary text-on-primary"
                    >
                      <Icon name="check" size={16} />
                    </span>
                  )}
                </button>
              )
            })}
          </div>
        </fieldset>

      </div>

      <div className="sticky bottom-0 mt-4 flex flex-col gap-1 border-t border-edge bg-canvas px-4 py-3">
        {/* In the sticky footer, so the failure is never hidden behind it on a short phone. */}
        {reason.isError && (
          <p role="alert" className="mb-2 border-l-4 border-l-error bg-error-bg p-3 text-body text-ink">
            {t('parent.reason.failed')}
          </p>
        )}
        <PrimaryButton onClick={send} disabled={chosen === null || sending}>
          {sending ? t('parent.reason.sending') : reason.isError ? t('parent.reason.retry') : t('parent.reason.send')}
        </PrimaryButton>
        {chosen === null && <p className="text-center text-caption text-ink-muted">{t('parent.reason.hint')}</p>}
        <button type="button" onClick={onDone} className="btn-link w-full justify-center">
          {t('parent.reason.skip')}
        </button>
      </div>
      <div className="px-4 pb-4">
        <HelpControl token={token} teacherName={message.teacherName} choice={message.help} />
        <StopControl token={token} childName={message.childName} />
      </div>
    </>
  )
}
