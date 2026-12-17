import { useTranslation } from 'react-i18next'
import { useAnnounce } from '../../components/useAnnounce'
import { useHelpful } from './useParentPage'

/**
 * "Was this helpful?" on Done (T-182): yes or no, if they want to. A tap sends it and another tap changes it. The teacher
 * and the team see only how many said yes and no for a lesson.
 */
export function HelpfulQuestion({ token, answer }: { token: string; answer: boolean | null | undefined }) {
  const { t } = useTranslation()
  const announce = useAnnounce()
  const helpful = useHelpful(token)
  const chosen = helpful.isPending ? helpful.variables : answer

  return (
    <fieldset className="card flex w-full flex-col gap-3 p-[14px] text-left">
      <legend className="sr-only">{t('parent.helpful.question')}</legend>
      <p aria-hidden="true" className="text-body font-bold">
        {t('parent.helpful.question')}
      </p>
      <div className="grid grid-cols-2 gap-3">
        {[true, false].map((value) => (
          <button
            key={String(value)}
            type="button"
            aria-pressed={chosen === value}
            disabled={helpful.isPending}
            onClick={() => helpful.mutate(value, { onSuccess: ({ waiting }) => announce(t(waiting ? 'parent.kept.waiting' : 'parent.helpful.thanks')) })}
            className={`min-h-target rounded-button border-2 px-4 text-label ${
              chosen === value ? 'border-primary bg-panel font-extrabold text-primary-strong' : 'border-border bg-surface text-ink'
            }`}
          >
            {t(value ? 'parent.helpful.yes' : 'parent.helpful.no')}
          </button>
        ))}
      </div>
      {helpful.isError ? (
        <p role="alert" className="border-l-4 border-l-error bg-error-bg p-3 text-body text-ink">
          {t('parent.helpful.failed')}
        </p>
      ) : (
        answer != null && <p className="text-caption text-ink-muted">{t('parent.helpful.thanks')}</p>
      )}
    </fieldset>
  )
}
