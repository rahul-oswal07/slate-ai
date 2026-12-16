import { useTranslation } from 'react-i18next'
import { type AdminChild, useSetConsent } from './useAdmin'

const ANSWERS = ['yes', 'no', 'nophone'] as const

/**
 * What the family's paper consent form says (T-153, D-133): saved as soon as another answer is tapped. Nothing is sent
 * on No or No phone. A family's own stop stays, whatever is chosen here (D-30).
 */
export function ConsentPicker({ child }: { child: AdminChild }) {
  const { t, i18n } = useTranslation()
  const set = useSetConsent()

  return (
    <fieldset className="flex min-w-0 flex-col gap-1">
      <legend className="text-caption text-ink-muted">
        {t('admin.children.consentLabel', { name: child.firstName })}
      </legend>
      <div className="flex flex-wrap gap-2">
        {ANSWERS.map((answer) => (
          <button
            key={answer}
            type="button"
            aria-pressed={child.consent === answer}
            disabled={set.isPending}
            onClick={() => {
              if (child.consent !== answer) {
                set.mutate({ id: child.id, consent: answer })
              }
            }}
            className={`${child.consent === answer ? 'btn-primary' : 'btn-secondary'} w-auto flex-1`}
          >
            {t(`admin.children.consent.${answer}`)}
          </button>
        ))}
      </div>
      {child.consentChangedAt && (
        <span className="text-caption text-ink-muted">
          {t('admin.children.consentChanged', {
            date: new Date(child.consentChangedAt).toLocaleDateString(i18n.language, { day: 'numeric', month: 'short', year: 'numeric' }),
            name: child.consentChangedBy ?? '',
          })}
        </span>
      )}
      {set.isSuccess && <output className="text-caption text-primary-strong">{t('admin.children.saved')}</output>}
      {set.isError && (
        <p role="alert" className="text-caption text-error">
          {t('admin.children.failed')}
        </p>
      )}
    </fieldset>
  )
}
