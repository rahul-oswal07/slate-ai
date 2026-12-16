import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { ApiError } from '../../api/client'
import { isPin, normalisePhone } from '../auth/session'
import { useAdminClasses } from './useAdminClasses'
import { type AdminTeacher, type TeacherRefused, useSaveTeacher } from './useAdmin'

const FIELD = 'min-h-target w-full rounded-button border-2 border-border bg-canvas px-3 text-body'

/** Add teacher (`teacher` null: name, phone, first PIN, classes) or Edit (name and phone) on /admin/teachers (T-151). */
export function TeacherForm({
  teacher,
  onDone,
  onCancel,
}: {
  teacher: AdminTeacher | null
  onDone: () => void
  onCancel: () => void
}) {
  const { t } = useTranslation()
  const save = useSaveTeacher()
  const id = useId()
  const nameRef = useRef<HTMLInputElement>(null)
  const [requestId] = useState(() => crypto.randomUUID())
  const [name, setName] = useState(teacher?.name ?? '')
  const [phone, setPhone] = useState(teacher?.phone ?? '')
  const [pin, setPin] = useState('')
  const [repeat, setRepeat] = useState('')
  const [classIds, setClassIds] = useState<string[]>([])
  const [error, setError] = useState<string | null>(null)

  useEffect(() => nameRef.current?.focus(), [])

  const problem = () => {
    if (name.trim() === '') {
      return t('admin.teachers.error.name')
    }
    if (normalisePhone(phone) === null) {
      return t('auth.error.phone')
    }
    if (teacher === null && !isPin(pin)) {
      return t('auth.error.pin')
    }
    return teacher === null && pin !== repeat ? t('admin.teachers.pinDiffers') : null
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const wrong = problem()
    setError(wrong)
    if (wrong) {
      return
    }
    save.mutate(
      // A new teacher keeps her ID over retries; each save of an edit is its own request.
      { id: teacher?.id ?? null, requestId: teacher ? crypto.randomUUID() : requestId, name: name.trim(), phone, pin, classIds },
      {
        onSuccess: onDone,
        onError: (failure) => {
          const reason = failure instanceof ApiError && failure.status === 409 ? (failure.body as TeacherRefused | null)?.reason : null
          setError(
            t(
              reason === 'phone-taken'
                ? 'admin.teachers.error.phoneTaken'
                : reason === 'self'
                  ? 'admin.teachers.error.ownPhone'
                  : 'admin.teachers.error.failed',
            ),
          )
        },
      },
    )
  }

  const pinProps = { type: 'password', inputMode: 'numeric', autoComplete: 'new-password', maxLength: 6, className: FIELD } as const

  return (
    <form onSubmit={submit} noValidate className="flex flex-col gap-3">
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-name`} className="text-label">
          {t('profile.name')}
        </label>
        <input
          ref={nameRef}
          id={`${id}-name`}
          value={name}
          maxLength={100}
          autoComplete="off"
          onChange={(event) => setName(event.target.value)}
          className={FIELD}
        />
      </div>
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-phone`} className="text-label">
          {t('auth.phone')}
        </label>
        <input
          id={`${id}-phone`}
          type="tel"
          inputMode="tel"
          autoComplete="off"
          placeholder={t('auth.phonePlaceholder')}
          value={phone}
          onChange={(event) => setPhone(event.target.value)}
          className={FIELD}
        />
      </div>
      {teacher === null && (
        <>
          <div className="flex flex-col gap-1">
            <label htmlFor={`${id}-pin`} className="text-label">
              {t('admin.teachers.firstPin')}
            </label>
            <input
              {...pinProps}
              id={`${id}-pin`}
              value={pin}
              aria-describedby={`${id}-pin-hint`}
              onChange={(event) => setPin(event.target.value)}
            />
            <p id={`${id}-pin-hint`} className="text-caption text-ink-muted">
              {t('auth.pinHint')}
            </p>
          </div>
          <div className="flex flex-col gap-1">
            <label htmlFor={`${id}-repeat`} className="text-label">
              {t('admin.teachers.firstPinAgain')}
            </label>
            <input {...pinProps} id={`${id}-repeat`} value={repeat} onChange={(event) => setRepeat(event.target.value)} />
          </div>
          <ClassChoices chosen={classIds} onChange={setClassIds} />
        </>
      )}
      {error && (
        <p role="alert" className="text-caption text-error">
          {error}
        </p>
      )}
      <div className="flex gap-2">
        <button type="submit" disabled={save.isPending} className="btn-primary w-auto flex-1">
          {t('common.save')}
        </button>
        <button type="button" onClick={onCancel} className="btn-secondary w-auto flex-1">
          {t('common.cancel')}
        </button>
      </div>
    </form>
  )
}

function ClassChoices({ chosen, onChange }: { chosen: string[]; onChange: (ids: string[]) => void }) {
  const { t } = useTranslation()
  const classes = useAdminClasses()
  return (
    <fieldset className="flex flex-col gap-1">
      <legend className="text-label">{t('admin.classes.title')}</legend>
      {classes.isError && <p className="text-caption text-error">{t('admin.failed')}</p>}
      {classes.data?.classes.map((cls) => (
        <label key={cls.id} className="flex min-h-target items-center gap-3 text-body">
          <input
            type="checkbox"
            checked={chosen.includes(cls.id)}
            onChange={() => onChange(chosen.includes(cls.id) ? chosen.filter((id) => id !== cls.id) : [...chosen, cls.id])}
            className="size-6 shrink-0 accent-primary"
          />
          {cls.name || t('admin.classes.noName')} ·{' '}
          {t('profile.classValue', { grade: cls.grade, medium: t(`missed.language.${cls.medium}`) })}
        </label>
      ))}
    </fieldset>
  )
}
