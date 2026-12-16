import { type ReactNode, useRef } from 'react'
import { useTranslation } from 'react-i18next'
import { Icon } from '../components/Icon'
import { useClassId, useCurrentClass } from '../features/auth/useCurrentClass'
import { useLedger } from '../features/missed/useLedger'
import { setSchoolDate, stepSchoolDate, useSchoolDate } from '../features/today/schoolDate'
import { istToday } from '../features/today/schoolTime'
import { addWeeks, mondayOf, shortDate, usePastWeek } from '../features/today/usePastWeek'

/** The admin switch (T-134): the demo teacher may act as a past day, while she has the demo class open (T-115). */
function useSwitchedOn() {
  return useCurrentClass()?.demo?.schoolDate === true
}

const arrow =
  'inline-flex min-h-target min-w-target shrink-0 items-center justify-center rounded-button border-2 border-border bg-surface align-middle text-ink disabled:opacity-40'

/**
 * How far back this class can look (T-170): the Monday of its first week with a register, once this week's ledger is
 * here. `canLook` is false when there is no earlier week, and then nothing shows.
 */
function useLookBack() {
  const past = usePastWeek()
  const first = useLedger(useClassId()).data?.firstWeekOf ?? null
  return { ...past, first, canLook: past.week !== null || (first !== null && first < past.thisWeek) }
}

/** `◀ … ▶` around the week for every class (T-170): back to the first week with a register, never past this week. */
function PastWeekArrows({ children }: { children: ReactNode }) {
  const { t } = useTranslation()
  const { week, thisWeek, first, canLook, show } = useLookBack()
  if (!canLook) {
    return <>{children}</>
  }
  const shown = week ?? thisWeek
  return (
    <span className="inline-flex max-w-full items-center gap-1">
      <button
        type="button"
        onClick={() => show(addWeeks(shown, -1))}
        disabled={first === null || shown <= first}
        aria-label={t('schoolDate.prevWeek')}
        className={arrow}
      >
        <Icon name="chevronLeft" size={20} />
      </button>
      <span className="min-w-0 px-1" aria-live="polite">
        {children}
      </span>
      <button
        type="button"
        onClick={() => show(addWeeks(shown, 1))}
        disabled={week === null}
        aria-label={t('schoolDate.nextWeek')}
        className={arrow}
      >
        <Icon name="chevronRight" size={20} />
      </button>
    </span>
  )
}

/** Under the arrows in a past week (T-170): that it can only be looked at, and the way back to this week. */
function PastWeekNote() {
  const { t } = useTranslation()
  const { week, show } = usePastWeek()
  return week === null ? null : (
    <>
      <span className="text-caption text-ink-muted">{t('pastWeek.readOnly')}</span>
      <button
        type="button"
        onClick={() => show(null)}
        className="min-h-target self-start text-label text-primary-strong underline underline-offset-4"
      >
        {t('pastWeek.backToThisWeek')}
      </button>
    </>
  )
}

/**
 * Arrows beside a screen's date (T-134, D-120): `◀ Today, Thursday 12 November ▶` on Today (a day per step) and
 * `◀ Week of 9 Nov ▶` on Missed, Back today and Week (a week per step). Tapping the date opens the calendar. Only for the
 * demo teacher with the /admin/demo switch on; for everyone else the week screens look back read-only (T-170) and Today's
 * date is just `children`. `children` must be inline content (it goes inside a button), so the screen keeps its own
 * heading around it.
 */
export function SchoolDateNav({ mode, children }: { mode: 'day' | 'week'; children: ReactNode }) {
  const { t } = useTranslation()
  const on = useSwitchedOn()
  const chosen = useSchoolDate()
  const calendar = useRef<HTMLInputElement>(null)

  if (!on) {
    return mode === 'week' ? <PastWeekArrows>{children}</PastWeekArrows> : <>{children}</>
  }

  const step = mode === 'week' ? 7 : 1

  return (
    <span className="inline-flex max-w-full items-center gap-1">
      <button
        type="button"
        onClick={() => stepSchoolDate(-step)}
        aria-label={t(mode === 'week' ? 'schoolDate.prevWeek' : 'schoolDate.prevDay')}
        className={arrow}
      >
        <Icon name="chevronLeft" size={20} />
      </button>
      <button
        type="button"
        onClick={() => openCalendar(calendar.current)}
        className="min-h-target min-w-0 rounded-button px-1 text-left underline decoration-dotted underline-offset-4"
      >
        {children}
        <span className="sr-only">, {t('schoolDate.choose')}</span>
      </button>
      <button
        type="button"
        onClick={() => stepSchoolDate(step)}
        disabled={!chosen}
        aria-label={t(mode === 'week' ? 'schoolDate.nextWeek' : 'schoolDate.nextDay')}
        className={arrow}
      >
        <Icon name="chevronRight" size={20} />
      </button>
      {/* The native calendar, opened from the date; one tab stop (the date button), so it is out of the tab order. */}
      <input
        ref={calendar}
        type="date"
        tabIndex={-1}
        aria-label={t('schoolDate.choose')}
        value={chosen ?? istToday()}
        max={istToday()}
        onChange={(event) => setSchoolDate(event.target.value || null)}
        className="sr-only"
      />
    </span>
  )
}

/** "Back to today" while a past day is chosen (T-134), or "Back to this week" in a past week (T-170); else nothing. */
export function BackToToday() {
  const { t } = useTranslation()
  const on = useSwitchedOn()
  const chosen = useSchoolDate()
  if (!on) {
    return <PastWeekNote />
  }
  if (!chosen) {
    return null
  }
  return (
    <button
      type="button"
      onClick={() => setSchoolDate(null)}
      className="min-h-target self-start text-label text-primary-strong underline underline-offset-4"
    >
      {t('schoolDate.backToday')}
    </button>
  )
}

function openCalendar(input: HTMLInputElement | null) {
  if (!input) {
    return
  }
  try {
    input.showPicker()
  } catch {
    // No showPicker (older browsers, tests) or not allowed here: focus it, which opens it on most phones.
    input.focus()
  }
}

/**
 * "◀ Week of 9 Nov ▶" under a week screen's title (Missed, Back today), with the way back (T-134, T-170). Nothing when
 * the class has no earlier week.
 */
export function SchoolWeekNav() {
  const { t, i18n } = useTranslation()
  const on = useSwitchedOn()
  const chosen = useSchoolDate()
  const { week, canLook } = useLookBack()
  if (!on && !canLook) {
    return null
  }
  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
      <p className="text-label">
        <SchoolDateNav mode="week">
          {t('schoolDate.weekOf', { date: shortDate(week ?? mondayOf(chosen ?? istToday()), i18n.language) })}
        </SchoolDateNav>
      </p>
      <BackToToday />
    </div>
  )
}
