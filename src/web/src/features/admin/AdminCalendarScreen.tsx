import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { ApiError } from '../../api/client'
import { formatSchoolDate } from '../today/schoolTime'
import { AdminPage, AdminQuery } from './AdminPage'
import { type AdminHoliday, useAddHoliday, useHolidays, useRemoveHoliday } from './useHolidays'

const FIELD = 'min-h-target w-full rounded-button border-2 border-border bg-canvas px-3 text-body'

/** /admin/calendar (T-163, D-134; admin only, D-131): holidays and breaks for every class, set ahead. */
export function AdminCalendarScreen() {
  const { t } = useTranslation()
  const calendar = useHolidays()
  return (
    <AdminPage title={t('admin.calendar.title')}>
      <p className="text-body text-ink-muted">{t('admin.calendar.intro')}</p>
      <AddHoliday />
      <AdminQuery query={calendar}>
        {({ today, holidays }) => (
          <>
            <HolidayList title={t('admin.calendar.coming')} holidays={holidays.filter((h) => h.to >= today)} />
            <HolidayList title={t('admin.calendar.past')} holidays={holidays.filter((h) => h.to < today).reverse()} />
          </>
        )}
      </AdminQuery>
    </AdminPage>
  )
}

function AddHoliday() {
  const { t } = useTranslation()
  const add = useAddHoliday()
  const id = useId()
  const [requestId, setRequestId] = useState(() => crypto.randomUUID())
  const [name, setName] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [error, setError] = useState<string | null>(null)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const wrong = name.trim() === '' ? 'name' : from === '' ? 'from' : to !== '' && to < from ? 'to' : null
    setError(wrong)
    if (wrong) {
      return
    }
    add.mutate(
      { requestId, name: name.trim(), from, to: to || null },
      {
        onSuccess: () => {
          setRequestId(crypto.randomUUID())
          setName('')
          setFrom('')
          setTo('')
        },
        onError: (failure) =>
          setError(
            failure instanceof ApiError && failure.status === 409
              ? 'overlaps'
              : failure instanceof ApiError && failure.status === 400
                ? 'to'
                : 'failed',
          ),
      },
    )
  }

  return (
    <form
      onSubmit={submit}
      noValidate
      aria-label={t('admin.calendar.add')}
      className="flex flex-col gap-3 rounded-card border-[1.5px] border-edge bg-surface p-3"
    >
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-name`} className="text-label">
          {t('admin.calendar.name')}
        </label>
        <input
          id={`${id}-name`}
          value={name}
          maxLength={60}
          autoComplete="off"
          onChange={(event) => setName(event.target.value)}
          className={FIELD}
        />
        <p className="text-caption text-ink-muted">{t('admin.calendar.nameHint')}</p>
      </div>
      <div className="flex flex-col gap-3 sm:flex-row">
        <div className="flex flex-1 flex-col gap-1">
          <label htmlFor={`${id}-from`} className="text-label">
            {t('admin.calendar.from')}
          </label>
          <input id={`${id}-from`} type="date" value={from} onChange={(event) => setFrom(event.target.value)} className={FIELD} />
        </div>
        <div className="flex flex-1 flex-col gap-1">
          <label htmlFor={`${id}-to`} className="text-label">
            {t('admin.calendar.to')}
          </label>
          <input
            id={`${id}-to`}
            type="date"
            min={from || undefined}
            value={to}
            onChange={(event) => setTo(event.target.value)}
            className={FIELD}
          />
        </div>
      </div>
      {error && (
        <p role="alert" className="text-caption text-error">
          {t(`admin.calendar.error.${error}`)}
        </p>
      )}
      {add.isSuccess && !error && <output className="text-caption text-primary-strong">{t('admin.calendar.added')}</output>}
      <button type="submit" disabled={add.isPending} className="btn-primary w-auto self-start">
        {t('admin.calendar.add')}
      </button>
    </form>
  )
}

function HolidayList({ title, holidays }: { title: string; holidays: AdminHoliday[] }) {
  const { t } = useTranslation()
  const id = useId()
  return (
    <section aria-labelledby={id} className="flex flex-col gap-2">
      <h2 id={id} className="text-body-lg font-semibold">
        {title}
      </h2>
      {holidays.length === 0 ? (
        <p className="text-body text-ink-muted">{t('admin.calendar.none')}</p>
      ) : (
        <ul className="flex flex-col gap-2">
          {holidays.map((holiday) => (
            <HolidayCard key={holiday.id} holiday={holiday} />
          ))}
        </ul>
      )}
    </section>
  )
}

function HolidayCard({ holiday }: { holiday: AdminHoliday }) {
  const { t, i18n } = useTranslation()
  const remove = useRemoveHoliday()
  const [confirming, setConfirming] = useState(false)
  const keepRef = useRef<HTMLButtonElement>(null)
  const date = (value: string) => formatSchoolDate(value, i18n.language)

  // The Remove button goes away while they are asked, so focus moves to the safe answer.
  useEffect(() => {
    if (confirming) {
      keepRef.current?.focus()
    }
  }, [confirming])

  return (
    <li className="flex flex-col gap-1 rounded-card border-[1.5px] border-edge bg-surface p-3">
      <h3 className="text-label break-words">{holiday.name}</h3>
      <p className="text-body">
        {holiday.from === holiday.to
          ? `${date(holiday.from)} ${holiday.from.slice(0, 4)}`
          : t('admin.calendar.range', { from: date(holiday.from), to: `${date(holiday.to)} ${holiday.to.slice(0, 4)}` })}
      </p>
      {holiday.classesWithRegister > 0 && (
        <p className="border-l-4 border-l-warning pl-2 text-caption">
          {t('admin.calendar.hasRegister', { count: holiday.classesWithRegister })}
        </p>
      )}
      {remove.isError && (
        <p role="alert" className="text-caption text-error">
          {t('admin.calendar.error.failed')}
        </p>
      )}
      {confirming ? (
        <div className="flex flex-col gap-2 rounded-card border-l-4 border-l-error bg-error-bg p-3">
          <p className="text-body">{t('admin.calendar.confirm', { name: holiday.name })}</p>
          <div className="flex gap-2">
            <button
              type="button"
              disabled={remove.isPending}
              onClick={() => remove.mutate(holiday.id, { onSettled: () => setConfirming(false) })}
              className="btn-primary w-auto flex-1"
            >
              {t('admin.calendar.remove')}
            </button>
            <button ref={keepRef} type="button" onClick={() => setConfirming(false)} className="btn-secondary w-auto flex-1">
              {t('admin.calendar.keep')}
            </button>
          </div>
        </div>
      ) : (
        <button
          type="button"
          aria-label={t('admin.calendar.removeOne', { name: holiday.name })}
          onClick={() => setConfirming(true)}
          className="btn-link min-h-target self-start"
        >
          {t('admin.calendar.remove')}
        </button>
      )}
    </li>
  )
}
