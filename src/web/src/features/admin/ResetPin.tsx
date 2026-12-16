import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { isPin } from '../auth/session'
import { type AdminTeacher, useResetPin } from './useAdmin'

/**
 * Reset PIN on a teacher's card (T-149): says what happens, then takes the new PIN twice. Saving ends every open
 * session of hers (D-132). The PIN is never shown again.
 */
export function ResetPin({ teacher }: { teacher: AdminTeacher }) {
  const { t } = useTranslation()
  const reset = useResetPin()
  const [open, setOpen] = useState(false)
  const [saved, setSaved] = useState(false)
  const [pin, setPin] = useState('')
  const [repeat, setRepeat] = useState('')
  const [error, setError] = useState<string | null>(null)
  const pinRef = useRef<HTMLInputElement>(null)
  const pinId = useId()
  const repeatId = useId()
  const errorId = useId()

  useEffect(() => {
    if (open) {
      pinRef.current?.focus()
    }
  }, [open])

  const close = () => {
    setOpen(false)
    setPin('')
    setRepeat('')
    setError(null)
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const problem = !isPin(pin) ? t('auth.error.pin') : pin !== repeat ? t('admin.teachers.pinDiffers') : null
    setError(problem)
    if (problem) {
      pinRef.current?.focus()
      return
    }
    reset.mutate(
      { id: teacher.id, pin },
      {
        onSuccess: () => {
          close()
          setSaved(true)
          // Forget the mutation's variables, which hold the PIN.
          reset.reset()
        },
        onError: () => setError(t('admin.teachers.pinFailed')),
      },
    )
  }

  if (!open) {
    return (
      <>
        {saved && <output className="text-caption text-primary-strong">{t('admin.teachers.pinSaved')}</output>}
        <button
          type="button"
          onClick={() => {
            setSaved(false)
            setOpen(true)
          }}
          className="btn-secondary w-auto self-start"
          aria-label={t('admin.teachers.resetFor', { name: teacher.name })}
        >
          {t('admin.teachers.reset')}
        </button>
      </>
    )
  }

  const inputProps = {
    type: 'password',
    inputMode: 'numeric',
    autoComplete: 'new-password',
    maxLength: 6,
    'aria-invalid': error !== null,
    'aria-describedby': error ? errorId : undefined,
    className: 'min-h-target rounded-card border-[1.5px] border-edge bg-surface px-3 text-body',
  } as const

  return (
    <form
      onSubmit={submit}
      noValidate
      className="flex flex-col gap-3 rounded-card border-l-4 border-l-error bg-error-bg p-3"
    >
      <p className="text-body">{t('admin.teachers.resetLead', { name: teacher.name })}</p>
      <div className="flex flex-col gap-1">
        <label htmlFor={pinId} className="text-label">
          {t('admin.teachers.newPin')}
        </label>
        <input {...inputProps} ref={pinRef} id={pinId} value={pin} onChange={(event) => setPin(event.target.value)} />
      </div>
      <div className="flex flex-col gap-1">
        <label htmlFor={repeatId} className="text-label">
          {t('admin.teachers.repeatPin')}
        </label>
        <input {...inputProps} id={repeatId} value={repeat} onChange={(event) => setRepeat(event.target.value)} />
      </div>
      <p className="text-caption text-ink-muted">{t('auth.pinHint')}</p>
      {error && (
        <p id={errorId} role="alert" className="text-caption text-error">
          {error}
        </p>
      )}
      <div className="flex gap-2">
        <button type="submit" disabled={reset.isPending} className="btn-primary w-auto flex-1">
          {t('admin.teachers.savePin')}
        </button>
        <button type="button" onClick={close} className="btn-secondary w-auto flex-1">
          {t('admin.teachers.cancel')}
        </button>
      </div>
    </form>
  )
}
