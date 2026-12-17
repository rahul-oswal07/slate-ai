import { useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Icon } from '../../components/Icon'
import { useAnnounce } from '../../components/useAnnounce'
import { ParentSheet } from './ParentParts'
import { HELP_CHOICES, type HelpChoice } from './types'
import { useHelp } from './useParentPage'

/**
 * "We need help" (T-181): in the footer of the family's pages, and a button on Done (`button`). Three fixed choices, no
 * free text and no voice, so nothing needs reading for safety. One tap sends it; another choice replaces it.
 */
export function HelpControl({
  token,
  teacherName,
  choice,
  button = false,
}: {
  token: string
  teacherName: string
  choice: HelpChoice | null | undefined
  button?: boolean
}) {
  const { t } = useTranslation()
  const [open, setOpen] = useState(false)
  return (
    <div className="flex w-full flex-col items-center gap-1 text-center">
      {choice && (
        <p className="text-body text-ink">
          {t('parent.help.told', { teacher: teacherName, choice: t(`parent.help.choice.${choice}`) })}
        </p>
      )}
      <button
        type="button"
        onClick={() => setOpen(true)}
        className={button ? 'btn-secondary' : 'btn-link w-full justify-center'}
      >
        {!button && <Icon name="helpCircle" size={16} />}
        {t(choice ? 'parent.help.change' : 'parent.help.title')}
      </button>
      {open && <HelpSheet token={token} teacherName={teacherName} choice={choice} onClose={() => setOpen(false)} />}
    </div>
  )
}

function HelpSheet({
  token,
  teacherName,
  choice,
  onClose,
}: {
  token: string
  teacherName: string
  choice: HelpChoice | null | undefined
  onClose: () => void
}) {
  const { t } = useTranslation()
  const announce = useAnnounce()
  const help = useHelp(token)
  const cancelRef = useRef<HTMLButtonElement>(null)
  return (
    <ParentSheet
      id="help"
      title={t('parent.help.title')}
      body={t('parent.help.body', { teacher: teacherName })}
      focusRef={cancelRef}
      onClose={onClose}
    >
      {help.isError && (
        <p role="alert" className="mt-3 border-l-4 border-l-error bg-error-bg p-3 text-body text-ink">
          {t('parent.helpful.failed')}
        </p>
      )}
      <div className="mt-4 flex flex-col gap-2">
        {HELP_CHOICES.map((value) => (
          <button
            key={value}
            type="button"
            aria-pressed={(help.isPending ? help.variables : choice) === value}
            disabled={help.isPending}
            onClick={() =>
              help.mutate(value, {
                onSuccess: ({ waiting }) => {
                  announce(t(waiting ? 'parent.kept.waiting' : 'parent.announce.sent'))
                  onClose()
                },
              })
            }
            className={`min-h-target w-full rounded-button border-2 px-4 text-label ${
              choice === value ? 'border-primary bg-panel font-extrabold text-primary-strong' : 'border-border bg-surface text-ink'
            }`}
          >
            {t(`parent.help.choice.${value}`)}
          </button>
        ))}
        <button ref={cancelRef} type="button" onClick={onClose} className="btn-link w-full justify-center no-underline">
          {t('parent.help.cancel')}
        </button>
      </div>
    </ParentSheet>
  )
}
