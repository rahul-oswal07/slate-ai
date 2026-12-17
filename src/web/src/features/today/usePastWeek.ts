import { useSearchParams } from 'react-router'
import { useCurrentClass } from '../auth/useCurrentClass'
import { istToday } from './schoolTime'

/** The Monday of the school week of `date` (yyyy-mm-dd), as the server's week (CompressionPlanner.Week). */
export function mondayOf(date: string) {
  const day = new Date(`${date}T12:00:00+05:30`)
  day.setUTCDate(day.getUTCDate() - ((day.getUTCDay() + 6) % 7))
  return istToday(day)
}

/** `monday` moved by whole weeks. */
export function addWeeks(monday: string, weeks: number) {
  const day = new Date(`${monday}T12:00:00+05:30`)
  day.setUTCDate(day.getUTCDate() + weeks * 7)
  return istToday(day)
}

/** "9 Nov" in the UI language. */
export function shortDate(date: string, language: string) {
  return new Intl.DateTimeFormat(language, { timeZone: 'Asia/Kolkata', day: 'numeric', month: 'short' }).format(
    new Date(`${date}T12:00:00+05:30`),
  )
}

/**
 * The past week she is looking at on Missed, Back today or Week (T-170): its Monday, from the URL (`?week=`), or null for
 * this week. Read-only: nothing is saved there, and the API refuses it too. Tapping the tab goes back to this week. The
 * demo teacher acting as a past day (T-134) has her own arrows, so this is off while that switch is on.
 */
export function usePastWeek() {
  const [params, setParams] = useSearchParams()
  const actsAsPastDay = useCurrentClass()?.demo?.schoolDate === true
  const thisWeek = mondayOf(istToday())
  const asked = params.get('week')
  const valid = asked !== null && /^\d{4}-\d{2}-\d{2}$/.test(asked) && !Number.isNaN(Date.parse(asked))
  const monday = valid ? mondayOf(asked) : null
  const week = !actsAsPastDay && monday !== null && monday < thisWeek ? monday : null

  return {
    week,
    thisWeek,
    /** For links that keep the week: "?week=2026-11-09", or nothing. */
    search: week ? `?week=${week}` : '',
    show: (next: string | null) =>
      setParams(
        (current) => {
          const changed = new URLSearchParams(current)
          if (next === null || next >= thisWeek) {
            changed.delete('week')
          } else {
            changed.set('week', next)
          }
          return changed
        },
        { replace: true },
      ),
  }
}
