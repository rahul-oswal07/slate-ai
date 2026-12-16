import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { ApiError } from '../../api/client'
import { SUPPORTED_LANGUAGES } from '../../i18n'
import { type AdminClass, type AdminClasses, type ClassForm, useSaveClass } from './useAdminClasses'

const GRADES = [1, 2, 3, 4, 5, 6, 7]
const FIELD = 'min-h-target w-full rounded-button border-2 border-border bg-canvas px-3 text-body'

/** New class (`cls` null) or Edit on the admin classes page (T-150). The grade is chosen once, for a new class. */
export function ClassFormFields({
  cls,
  teachers,
  onDone,
  onCancel,
}: {
  cls: AdminClass | null
  teachers: AdminClasses['teachers']
  onDone: () => void
  onCancel: () => void
}) {
  const { t } = useTranslation()
  const save = useSaveClass()
  const id = useId()
  const nameRef = useRef<HTMLInputElement>(null)
  const [requestId] = useState(() => crypto.randomUUID())
  const [attempt, setAttempt] = useState(0)
  const [error, setError] = useState<string | null>(null)
  const [form, setForm] = useState<ClassForm>(() => ({
    name: cls?.name ?? '',
    grade: cls?.grade ?? 3,
    medium: cls?.medium ?? 'kn',
    teacherIds: cls?.teachers.map((teacher) => teacher.id) ?? [],
    mainTeacherId: cls?.teachers.find((teacher) => teacher.main)?.id ?? '',
  }))

  useEffect(() => nameRef.current?.focus(), [])

  const toggle = (teacherId: string) =>
    setForm((current) => {
      const teacherIds = current.teacherIds.includes(teacherId)
        ? current.teacherIds.filter((other) => other !== teacherId)
        : [...current.teacherIds, teacherId]
      // The main teacher is always one of them.
      const mainTeacherId = teacherIds.includes(current.mainTeacherId) ? current.mainTeacherId : (teacherIds[0] ?? '')
      return { ...current, teacherIds, mainTeacherId }
    })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const problem =
      form.name.trim() === ''
        ? t('admin.classes.error.name')
        : form.teacherIds.length === 0
          ? t('admin.classes.error.teachers')
          : null
    setError(problem)
    if (problem) {
      return
    }
    save.mutate(
      // A new class keeps its ID over retries; each save of an edit is its own request.
      { id: cls?.id ?? null, requestId: cls ? crypto.randomUUID() : requestId, form },
      {
        onSuccess: onDone,
        onError: (failure) => {
          setAttempt(attempt + 1)
          setError(
            t(
              failure instanceof ApiError && failure.status === 409
                ? 'admin.classes.error.nameTaken'
                : 'admin.classes.error.failed',
            ),
          )
        },
      },
    )
  }

  return (
    <form onSubmit={submit} noValidate className="flex flex-col gap-3">
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-name`} className="text-label">
          {t('admin.classes.name')}
        </label>
        <input
          ref={nameRef}
          id={`${id}-name`}
          value={form.name}
          maxLength={20}
          placeholder="3A"
          autoComplete="off"
          onChange={(event) => setForm({ ...form, name: event.target.value })}
          className={FIELD}
        />
      </div>
      {cls === null && (
        <div className="flex flex-col gap-1">
          <label htmlFor={`${id}-grade`} className="text-label">
            {t('admin.classes.grade')}
          </label>
          <select
            id={`${id}-grade`}
            value={form.grade}
            onChange={(event) => setForm({ ...form, grade: Number(event.target.value) })}
            className={FIELD}
          >
            {GRADES.map((grade) => (
              <option key={grade} value={grade}>
                {grade}
              </option>
            ))}
          </select>
        </div>
      )}
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-medium`} className="text-label">
          {t('admin.classes.medium')}
        </label>
        <select
          id={`${id}-medium`}
          value={form.medium}
          onChange={(event) => setForm({ ...form, medium: event.target.value })}
          className={FIELD}
        >
          {SUPPORTED_LANGUAGES.map((language) => (
            <option key={language} value={language}>
              {t(`missed.language.${language}`)}
            </option>
          ))}
        </select>
      </div>
      <fieldset className="flex flex-col gap-1">
        <legend className="text-label">{t('admin.classes.teachers')}</legend>
        {teachers.map((teacher) => (
          <label key={teacher.id} className="flex min-h-target items-center gap-3 text-body">
            <input
              type="checkbox"
              checked={form.teacherIds.includes(teacher.id)}
              onChange={() => toggle(teacher.id)}
              className="size-6 shrink-0 accent-primary"
            />
            {teacher.name}
          </label>
        ))}
      </fieldset>
      {form.teacherIds.length > 0 && (
        <div className="flex flex-col gap-1">
          <label htmlFor={`${id}-main`} className="text-label">
            {t('admin.classes.main')}
          </label>
          <select
            id={`${id}-main`}
            value={form.mainTeacherId}
            aria-describedby={`${id}-main-hint`}
            onChange={(event) => setForm({ ...form, mainTeacherId: event.target.value })}
            className={FIELD}
          >
            {teachers
              .filter((teacher) => form.teacherIds.includes(teacher.id))
              .map((teacher) => (
                <option key={teacher.id} value={teacher.id}>
                  {teacher.name}
                </option>
              ))}
          </select>
          <p id={`${id}-main-hint`} className="text-caption text-ink-muted">
            {t('admin.classes.mainHint')}
          </p>
        </div>
      )}
      {error && (
        <p key={attempt} role="alert" className="text-caption text-error">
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
