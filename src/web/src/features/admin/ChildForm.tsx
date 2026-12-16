import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { type Language, SUPPORTED_LANGUAGES } from '../../i18n'
import type { AdminChild, AdminChildren } from './useAdmin'
import { classLabel, problemsOf, useAddChild, useEditChild } from './useAdminRoster'

const FIELD = 'min-h-target w-full rounded-button border-2 border-border bg-canvas px-3 text-body'

/**
 * Add a child (`child` null) or edit one on /admin/children (T-152). The home language and numbers of a child who is
 * already there have their own controls on the row. Another class moves the child.
 */
export function ChildForm({
  child,
  classId,
  classes,
  onDone,
  onCancel,
}: {
  child: AdminChild | null
  classId: string
  classes: AdminChildren['classes']
  onDone: () => void
  onCancel: () => void
}) {
  const { t } = useTranslation()
  const add = useAddChild()
  const edit = useEditChild()
  const save = child ? edit : add
  const id = useId()
  const firstRef = useRef<HTMLInputElement>(null)
  const [requestId] = useState(() => crypto.randomUUID())
  const [rollNo, setRollNo] = useState(child ? String(child.rollNo) : '')
  const [firstName, setFirstName] = useState(child?.firstName ?? '')
  const [homeLanguage, setHomeLanguage] = useState<Language>('kn')
  const [phone, setPhone] = useState('')
  const [phone2, setPhone2] = useState('')
  const [toClass, setToClass] = useState(classId)

  useEffect(() => firstRef.current?.focus(), [])

  const problems = problemsOf(save.error)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    // 0 isn't a roll number, so the API names the problem.
    const roll = /^\d{1,4}$/.test(rollNo.trim()) ? Number(rollNo) : 0
    if (child) {
      edit.mutate({ id: child.id, classId: toClass, rollNo: roll, firstName }, { onSuccess: onDone })
    } else {
      add.mutate({ requestId, classId, rollNo: roll, firstName, homeLanguage, phone, phone2 }, { onSuccess: onDone })
    }
  }

  const text = (key: string, label: string, value: string, set: (value: string) => void, props: object = {}) => (
    <div className="flex flex-col gap-1">
      <label htmlFor={`${id}-${key}`} className="text-label">
        {label}
      </label>
      <input
        id={`${id}-${key}`}
        value={value}
        autoComplete="off"
        onChange={(event) => set(event.target.value)}
        className={FIELD}
        {...props}
      />
    </div>
  )

  return (
    <form onSubmit={submit} noValidate className="flex flex-col gap-3">
      {text('roll', t('admin.children.rollNo'), rollNo, setRollNo, { ref: firstRef, inputMode: 'numeric', maxLength: 3 })}
      {text('name', t('admin.children.firstName'), firstName, setFirstName, { maxLength: 50 })}
      {child ? (
        <div className="flex flex-col gap-1">
          <label htmlFor={`${id}-class`} className="text-label">
            {t('admin.children.inClass')}
          </label>
          <select id={`${id}-class`} value={toClass} onChange={(event) => setToClass(event.target.value)} className={FIELD}>
            {classes.map((cls) => (
              <option key={cls.id} value={cls.id}>
                {classLabel(cls)}
              </option>
            ))}
          </select>
          {toClass !== classId && <p className="text-caption text-ink-muted">{t('admin.children.moveHint')}</p>}
        </div>
      ) : (
        <>
          <div className="flex flex-col gap-1">
            <label htmlFor={`${id}-language`} className="text-label">
              {t('admin.children.homeLanguage')}
            </label>
            <select
              id={`${id}-language`}
              value={homeLanguage}
              onChange={(event) => setHomeLanguage(event.target.value as Language)}
              className={FIELD}
            >
              {SUPPORTED_LANGUAGES.map((code) => (
                <option key={code} value={code}>
                  {t(`missed.language.${code}`)}
                </option>
              ))}
            </select>
          </div>
          {text('phone', t('admin.children.optionalNumber', { slot: 1 }), phone, setPhone, { type: 'tel', inputMode: 'tel' })}
          {text('phone2', t('admin.children.optionalNumber', { slot: 2 }), phone2, setPhone2, { type: 'tel', inputMode: 'tel' })}
          <p className="text-caption text-ink-muted">{t('admin.children.consentHint')}</p>
        </>
      )}
      {save.isError && (
        <div role="alert" className="text-caption text-error">
          {problems.length === 0 ? (
            <p>{t('admin.children.failed')}</p>
          ) : (
            problems.map((problem) => <p key={problem}>{t(`admin.children.problem.${problem}`)}</p>)
          )}
        </div>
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
