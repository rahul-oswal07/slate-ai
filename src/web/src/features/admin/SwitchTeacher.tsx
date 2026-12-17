import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { ApiError } from '../../api/client'
import { type AdminTeacher, type TeacherRefused, useSwitchTeacher } from './useAdmin'

/**
 * Switch off, or on again, on a teacher's card (T-151). Off asks first: she can't sign in, and what she approved and
 * recorded stays. The main teacher of a class needs another main teacher there first.
 */
export function SwitchTeacher({ teacher }: { teacher: AdminTeacher }) {
  const { t } = useTranslation()
  const change = useSwitchTeacher()
  const [confirming, setConfirming] = useState(false)
  const cancelRef = useRef<HTMLButtonElement>(null)
  const off = Boolean(teacher.switchedOffAt)

  useEffect(() => {
    if (confirming) {
      cancelRef.current?.focus()
    }
  }, [confirming])

  const refused =
    change.error instanceof ApiError && change.error.status === 409 ? (change.error.body as TeacherRefused | null) : null
  const error = !change.isError
    ? null
    : refused?.reason === 'main-teacher'
      ? t('admin.teachers.error.main', { classes: (refused.classes ?? []).join(', ') })
      : t(refused?.reason === 'self' ? 'admin.teachers.error.self' : 'admin.teachers.error.failed')

  return (
    <>
      {error && (
        <p role="alert" className="text-caption text-error">
          {error}
        </p>
      )}
      {confirming ? (
        <div className="flex flex-col gap-2 rounded-card border-l-4 border-l-error bg-error-bg p-3">
          <p className="text-body">{t('admin.teachers.confirmOff', { name: teacher.name })}</p>
          <div className="flex gap-2">
            <button
              type="button"
              disabled={change.isPending}
              onClick={() => change.mutate({ id: teacher.id, off: true }, { onSettled: () => setConfirming(false) })}
              className="btn-primary w-auto flex-1"
            >
              {t('admin.teachers.yesOff')}
            </button>
            <button
              ref={cancelRef}
              type="button"
              onClick={() => setConfirming(false)}
              className="btn-secondary w-auto flex-1"
            >
              {t('admin.teachers.cancel')}
            </button>
          </div>
        </div>
      ) : (
        <button
          type="button"
          disabled={change.isPending}
          onClick={() => {
            change.reset()
            if (off) {
              change.mutate({ id: teacher.id, off: false })
            } else {
              setConfirming(true)
            }
          }}
          aria-label={t(off ? 'admin.teachers.onFor' : 'admin.teachers.offFor', { name: teacher.name })}
          className="btn-secondary w-auto self-start"
        >
          {t(off ? 'admin.teachers.on' : 'admin.teachers.off')}
        </button>
      )}
    </>
  )
}
