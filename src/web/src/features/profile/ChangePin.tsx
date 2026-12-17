import { useMutation } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { api, ApiError, NetworkError } from '../../api/client'
import { isPin, type Me } from '../auth/session'

type Field = 'current' | 'next'
type Failure = { field: Field; message: string }

/** What the API says went wrong with one of the fields (a 400's `errors`). */
function wrongField(body: unknown): 'currentPin' | 'newPin' | null {
  const errors = typeof body === 'object' && body !== null ? (body as { errors?: Record<string, unknown> }).errors : undefined
  return errors?.currentPin ? 'currentPin' : errors?.newPin ? 'newPin' : null
}

/**
 * Change PIN on Profile (T-174): the current PIN, then the new one twice. Her other phones are signed out (D-132); this
 * one stays. Teachers of the demo class share their logins, so for them only an admin changes it (D-135).
 */
export function ChangePin({ me }: { me: Me }) {
  const { t, i18n } = useTranslation()
  const id = useId()
  const [open, setOpen] = useState(false)
  const [saved, setSaved] = useState(false)
  const [current, setCurrent] = useState('')
  const [pin, setPin] = useState('')
  const [repeat, setRepeat] = useState('')
  const [failure, setFailure] = useState<Failure | null>(null)
  const [requestId, setRequestId] = useState(() => crypto.randomUUID())
  const currentRef = useRef<HTMLInputElement>(null)
  const pinRef = useRef<HTMLInputElement>(null)
  const change = useMutation({
    mutationFn: (body: { clientRequestId: string; currentPin: string; newPin: string }) =>
      api<void>('/api/me/pin', { method: 'POST', body }),
    // React Query keeps a mutation's variables; don't keep her PINs in memory once the form has gone.
    gcTime: 0,
  })

  useEffect(() => {
    if (open) {
      currentRef.current?.focus()
    }
  }, [open])

  if (me.demo || me.classes?.some((c) => c.demo)) {
    return <p className="text-caption text-ink-muted">{t('profile.pin.demo')}</p>
  }

  const close = () => {
    setOpen(false)
    setCurrent('')
    setPin('')
    setRepeat('')
    setFailure(null)
    change.reset()
  }

  const fail = (field: Field, message: string) => {
    setFailure({ field, message })
    ;(field === 'current' ? currentRef : pinRef).current?.focus()
  }

  const explain = (error: Error) => {
    if (error instanceof NetworkError) {
      return fail('current', t('profile.pin.offline'))
    }
    if (error instanceof ApiError && error.status === 429) {
      const until = (error.body as { lockedUntil?: string } | null)?.lockedUntil
      const time = until && new Intl.DateTimeFormat(i18n.language, { hour: 'numeric', minute: '2-digit' }).format(new Date(until))
      return fail('current', t('auth.error.locked', { time }))
    }
    if (error instanceof ApiError && error.status === 409) {
      return fail('current', t('profile.pin.demo'))
    }
    const field = error instanceof ApiError && error.status === 400 ? wrongField(error.body) : null
    if (field === 'currentPin') {
      setCurrent('')
      return fail('current', t('profile.pin.wrong'))
    }
    return field === 'newPin' ? fail('next', t('profile.pin.same')) : fail('current', t('admin.teachers.pinFailed'))
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (!isPin(current)) {
      return fail('current', t('auth.error.pin'))
    }
    if (!isPin(pin)) {
      return fail('next', t('auth.error.pin'))
    }
    if (pin !== repeat) {
      return fail('next', t('admin.teachers.pinDiffers'))
    }
    if (pin === current) {
      return fail('next', t('profile.pin.same'))
    }
    setFailure(null)
    change.mutate(
      { clientRequestId: requestId, currentPin: current, newPin: pin },
      {
        onSuccess: () => {
          close()
          setSaved(true)
          setRequestId(crypto.randomUUID())
        },
        onError: (error) => {
          // Only a request whose answer never came is the same one when she tries again.
          if (!(error instanceof NetworkError)) {
            setRequestId(crypto.randomUUID())
          }
          explain(error)
        },
      },
    )
  }

  if (!open) {
    return (
      <div className="flex flex-col gap-2">
        {saved && <output className="text-body text-primary-strong">{t('profile.pin.saved')}</output>}
        <button
          type="button"
          onClick={() => {
            setSaved(false)
            setOpen(true)
          }}
          className="btn-secondary w-auto self-start"
        >
          {t('profile.pin.change')}
        </button>
      </div>
    )
  }

  const field = (name: string, label: string, value: string, set: (value: string) => void, wrong: boolean) => ({
    label,
    input: {
      id: `${id}-${name}`,
      type: 'password',
      inputMode: 'numeric',
      maxLength: 6,
      autoComplete: name === 'current' ? 'current-password' : 'new-password',
      value,
      onChange: (event: { target: { value: string } }) => set(event.target.value.replace(/\D/g, '')),
      'aria-invalid': wrong,
      'aria-describedby': wrong ? `${id}-error` : undefined,
      className: 'min-h-target w-full rounded-button border-2 border-border bg-canvas px-3 text-body',
    } as const,
  })
  const fields = [
    { ref: currentRef, ...field('current', t('profile.pin.current'), current, setCurrent, failure?.field === 'current') },
    { ref: pinRef, ...field('new', t('admin.teachers.newPin'), pin, setPin, failure?.field === 'next') },
    { ref: undefined, ...field('repeat', t('admin.teachers.repeatPin'), repeat, setRepeat, failure?.field === 'next') },
  ]

  return (
    <form onSubmit={submit} noValidate aria-label={t('profile.pin.change')} className="card flex flex-col gap-3 p-[14px]">
      <p className="text-body">{t('profile.pin.lead')}</p>
      {fields.map(({ ref, label, input }) => (
        <div key={input.id} className="flex flex-col gap-1">
          <label htmlFor={input.id} className="text-label">
            {label}
          </label>
          <input ref={ref} {...input} />
        </div>
      ))}
      <p className="text-caption text-ink-muted">{t('auth.pinHint')}</p>
      {failure && (
        <p id={`${id}-error`} role="alert" className="text-caption text-error">
          {failure.message}
        </p>
      )}
      <div className="flex gap-2">
        <button type="submit" disabled={change.isPending} className="btn-primary w-auto flex-1">
          {t('admin.teachers.savePin')}
        </button>
        <button type="button" onClick={close} className="btn-secondary w-auto flex-1">
          {t('admin.teachers.cancel')}
        </button>
      </div>
    </form>
  )
}
