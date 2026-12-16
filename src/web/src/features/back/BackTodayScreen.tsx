import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Icon } from '../../components/Icon'
import { useAnnounce } from '../../components/useAnnounce'
import { useFocusOnMount } from '../../components/useFocusOnMount'
import { useClassId } from '../auth/useCurrentClass'
import { pageText } from '../lessons/lessonText'
import { sumQuestion } from '../parent/sumQuestion'
import { levelOf } from '../missed/levels'
import { useLedger } from '../missed/useLedger'
import { LevelTag } from '../today/LevelTag'
import { useSchoolToday } from '../today/schoolDate'
import type { BuddyCard } from './types'
import { useBuddyCards, useBuddyWeek, useSaveTicks } from './useBuddyCards'
import { usePastWeek } from '../today/usePastWeek'
import { SchoolWeekNav } from '../../app/SchoolDateNav'

/** "was present both days" fits only 2 days (T5 §5): pick the wording from the numbers. */
function buddyLabel(t: ReturnType<typeof useTranslation>['t'], present: number, missed: number) {
  if (present < missed) {
    return t('back.buddySome', { present, count: missed })
  }
  return missed === 1
    ? t('back.buddyOneDay')
    : missed === 2
      ? t('back.buddyBothDays')
      : t('back.buddyAllDays', { count: missed })
}

/** The section title: sums to work out, numbers to build with sticks, or questions. */
function itemsTitle(t: ReturnType<typeof useTranslation>['t'], kind: string | null) {
  if (kind === 'count') {
    return t('back.makeTitle')
  }
  return kind === 'placeValue' || kind === 'biggest' || kind === 'smallest'
    ? t('back.questionsTitle')
    : t('back.sumsTitle')
}

/** "Tue, 10 Nov" in the UI language: the day the child came back, on a past week's card. */
function cameBack(date: string, language: string) {
  return new Intl.DateTimeFormat(language, { weekday: 'short', day: 'numeric', month: 'short', timeZone: 'UTC' }).format(
    new Date(`${date}T00:00:00Z`),
  )
}

/** One item as the children read it. Numbers stay Latin digits, as in the textbook. */
function itemText(t: ReturnType<typeof useTranslation>['t'], kind: string | null, question: string) {
  switch (kind) {
    case 'count':
      return t('back.task.count', { n: question })
    case 'placeValue':
    case 'biggest':
    case 'smallest':
      return t(`back.task.${kind}`, { question })
    default:
      // add, sub, expanded: a sum to work out.
      return sumQuestion(question)
  }
}

/**
 * T5 Back today (FR-12): a buddy card for every child who came back, one at a time with Prev / Next, printable.
 * Everything on the card is made by code (no AI). Never shows the family's channel or a score (B-20). A past week (T-170)
 * shows every card of that week with the day each child came back and her ticks, to look at only.
 */
export function BackTodayScreen() {
  const { t } = useTranslation()
  const headingRef = useFocusOnMount<HTMLHeadingElement>()
  const classId = useClassId()
  const today = useSchoolToday()
  const { week: past } = usePastWeek()
  const now = useBuddyCards(classId, today)
  const then = useBuddyWeek(classId, past)
  const query = past ? then : now
  // Each week starts at its first card.
  const [{ shown, at }, setAt] = useState({ shown: past, at: 0 })
  const index = shown === past ? at : 0
  const cards: DatedCard[] = past
    ? (then.data?.days ?? []).flatMap((day) => day.cards.map((c) => ({ ...c, date: day.date })))
    : (now.data?.cards ?? []).map((c) => ({ ...c, date: today }))
  const current = Math.min(index, Math.max(cards.length - 1, 0))
  const card = cards[current]

  return (
    <section aria-labelledby="back-title" className="flex flex-col gap-4 px-4 py-4">
      <h1 id="back-title" ref={headingRef} tabIndex={-1} className="text-title print:hidden">
        {t(past ? 'pastWeek.backTitle' : 'back.title')}
      </h1>
      <div className="print:hidden">
        <SchoolWeekNav />
      </div>

      {query.data?.savedAt && (
        <output className="block border-l-4 border-l-warning bg-surface p-3 text-body text-ink print:hidden">
          {t('back.offline')}
        </output>
      )}

      {query.isError && !query.data ? (
        <div role="alert" className="flex flex-col gap-3 border-l-4 border-l-error bg-error-bg p-3 text-body text-ink">
          {t('back.loadFailed')}
          <button
            type="button"
            onClick={() => void query.refetch()}
            className="min-h-target rounded-button border-2 border-border bg-surface px-4 text-label"
          >
            {t('common.tryAgain')}
          </button>
        </div>
      ) : query.data && cards.length === 0 ? (
        <div className="flex flex-col items-center gap-3 py-8 text-center">
          <Icon name="users" size={56} className="text-ink-muted" />
          <h2 className="text-title">{t(past ? 'pastWeek.backNone' : 'back.noneTitle')}</h2>
          {!past && <p className="text-body text-ink-muted">{t('back.noneBody')}</p>}
        </div>
      ) : card ? (
        <Cards classId={classId} past={past} cards={cards} index={current} onMove={(next) => setAt({ shown: past, at: next })} />
      ) : null}
    </section>
  )
}

/** A card with the day the child came back: today, or a day of the past week. */
type DatedCard = BuddyCard & { date: string }

function Cards({
  classId,
  past,
  cards,
  index,
  onMove,
}: {
  classId: string
  past: string | null
  cards: DatedCard[]
  index: number
  onMove: (index: number) => void
}) {
  const { t, i18n } = useTranslation()
  const announce = useAnnounce()
  const nameRef = useRef<HTMLHeadingElement>(null)
  const moved = useRef(false)
  const card = cards[index] as DatedCard
  const save = useSaveTicks(classId, card.date)
  const next = cards[index + 1]
  // The lessons of this absence are the child's latest `missedDays` missed lessons before they came back, in the ledger.
  const ledgerChild = useLedger(classId, past).data?.children.find((c) => c.childId === card.childId)
  const missed = (ledgerChild?.missedLessons ?? []).filter((l) => l.date < card.date)
  const level = card.missedDays > 0 ? levelOf(missed.slice(-card.missedDays)) : null

  // Moving between cards keeps focus on the card's heading (B-19); not on first open (the page title has it).
  useEffect(() => {
    if (moved.current) {
      nameRef.current?.focus()
    }
  }, [index])

  const move = (to: number) => {
    moved.current = true
    save.reset()
    onMove(to)
  }

  return (
    <>
      <p className="text-caption text-ink-muted print:hidden">
        {t('back.position', { i: index + 1, n: cards.length })}
        {next && ` · ${t('back.next', { name: next.firstName })}`}
      </p>

      {/* The catch-up's level (T-97, D-130) is for her, so it sits above the card and never prints: the card and its
          printout show no result or score (B-20, T5 card). */}
      {level && (
        <p className="flex flex-wrap items-center gap-2 text-caption text-ink-muted print:hidden">
          {t('back.level')}
          <LevelTag level={level} />
        </p>
      )}

      <article
        aria-labelledby={`card-${card.childId}`}
        className="flex flex-col gap-4 rounded-card border-2 border-border bg-surface p-4 print:border-black print:text-black"
      >
        <div>
          <h2 id={`card-${card.childId}`} ref={nameRef} tabIndex={-1} className="text-title">
            {card.firstName}
          </h2>
          <p className="text-caption text-ink-muted">
            {past && `${cameBack(card.date, i18n.language)} · `}
            {t('back.daysAway', { count: card.daysAway })}
          </p>
        </div>

        <div className="flex items-start gap-3 rounded-card border-2 border-primary bg-panel p-3 print:bg-white">
          <Icon name="users" size={22} className="mt-1 shrink-0 text-primary-strong" />
          {card.buddy ? (
            <div>
              <p className="text-caption text-primary-strong">
                {buddyLabel(t, card.buddy.presentDays, card.missedDays)}
              </p>
              <p className="text-label">
                {card.buddy.firstName} · {t('back.minutes', { n: 10 })}
              </p>
            </div>
          ) : (
            <div>
              <p className="text-label">{t('back.teacherLed')}</p>
              <p className="text-caption text-ink-muted">{t('back.teacherLedWhy')}</p>
            </div>
          )}
        </div>

        {card.competencyId === null ? (
          <p className="text-body text-ink-muted">{t('back.noLesson')}</p>
        ) : (
          <>
            {card.sums.length > 0 && (
              <section aria-labelledby={`sums-${card.childId}`} className="flex flex-col gap-2">
                <h3 id={`sums-${card.childId}`} className="text-caption font-bold text-ink-muted">
                  {itemsTitle(t, card.practiceKind)}
                </h3>
                <ol className="flex flex-col gap-1">
                  {card.sums.map((sum) => (
                    <li key={sum.question} className="text-title font-bold">
                      {itemText(t, card.practiceKind, sum.question)}
                    </li>
                  ))}
                </ol>
                {/* Making a number with sticks has nothing to look up: no answers to show. */}
                {card.practiceKind !== 'count' && (
                  <details className="text-body print:hidden">
                    <summary className="flex min-h-target cursor-pointer items-center text-label text-primary-strong">
                      {t('back.answers')}
                    </summary>
                    <ol className="flex flex-col gap-1 pb-1">
                      {card.sums.map((sum) => (
                        <li key={sum.question} lang="en">
                          {sum.question} → {sum.answer}
                        </li>
                      ))}
                    </ol>
                  </details>
                )}
              </section>
            )}

            {card.keyWordsKn.length > 0 && (
              <section aria-labelledby={`words-${card.childId}`} className="flex flex-col gap-2">
                <h3 id={`words-${card.childId}`} className="text-caption font-bold text-ink-muted">
                  {t('back.keywordsTitle')}
                </h3>
                <p className="flex flex-wrap gap-2">
                  {card.keyWordsKn.map((word) => (
                    <span key={word} lang="kn" className="rounded-pill bg-panel px-3 py-1 text-label print:bg-white">
                      {word}
                    </span>
                  ))}
                </p>
              </section>
            )}

            {card.homework && (
              <div className="flex min-h-target items-center gap-3 border-t border-divider pt-3">
                <input
                  id={`homework-${card.childId}`}
                  type="checkbox"
                  checked={card.homeworkReturned}
                  disabled={save.isPending || past !== null}
                  aria-describedby={`homework-page-${card.childId}`}
                  onChange={(event) => save.mutate({ childId: card.childId, homeworkReturned: event.target.checked })}
                  className="size-6 shrink-0 accent-primary"
                />
                <span className="flex flex-col">
                  <label htmlFor={`homework-${card.childId}`} className="text-label">
                    {t('back.homework')}
                  </label>
                  <span id={`homework-page-${card.childId}`} className="text-caption text-ink-muted">
                    {card.homework.book === 'nalikali'
                      ? pageText(t, card.homework)
                      : card.homework.part === null
                        ? t('back.homeworkPageNoPart', { page: card.homework.page })
                        : t('back.homeworkPage', { part: card.homework.part, page: card.homework.page })}
                  </span>
                </span>
              </div>
            )}
          </>
        )}
      </article>

      {save.isError && (
        <p role="alert" className="border-l-4 border-l-error bg-error-bg p-3 text-body text-ink print:hidden">
          {t('back.saveFailed')}
        </p>
      )}

      <div className="flex items-center justify-center gap-2 print:hidden">
        <button
          type="button"
          aria-label={t('back.prev')}
          disabled={index === 0}
          onClick={() => move(index - 1)}
          className="flex min-h-target min-w-target items-center justify-center rounded-button border-2 border-border bg-surface text-ink disabled:border-divider disabled:bg-canvas disabled:text-ink-muted"
        >
          <Icon name="arrowLeft" />
        </button>
        <button
          type="button"
          aria-label={t('back.print')}
          onClick={() => window.print()}
          className="flex min-h-target min-w-target items-center justify-center rounded-button border-2 border-border bg-surface text-ink"
        >
          <Icon name="printer" />
        </button>
        <button
          type="button"
          aria-label={t('back.nextCard')}
          disabled={index === cards.length - 1}
          onClick={() => move(index + 1)}
          className="flex min-h-target min-w-target items-center justify-center rounded-button border-2 border-border bg-surface text-ink disabled:border-divider disabled:bg-canvas disabled:text-ink-muted"
        >
          <Icon name="chevronRight" />
        </button>
      </div>

      <div className="print:hidden">
        {card.done ? (
          <div className="flex items-center justify-between gap-3 border-l-4 border-l-primary bg-surface p-3">
            <span className="flex items-center gap-2 text-body">
              <Icon name="checkCircle" size={20} className="text-primary-strong" />
              {t('back.doneBanner')}
            </span>
            {!past && (
              <button
                type="button"
                disabled={save.isPending}
                onClick={() => save.mutate({ childId: card.childId, done: false })}
                className="min-h-target rounded-md px-3 text-label text-primary-strong underline"
              >
                {t('back.undo')}
              </button>
            )}
          </div>
        ) : past ? (
          <p className="text-body text-ink-muted">{t('pastWeek.buddyNotDone')}</p>
        ) : (
          <button
            type="button"
            disabled={save.isPending}
            onClick={() =>
              save.mutate({ childId: card.childId, done: true }, { onSuccess: () => announce(t('announce.buddyDone')) })
            }
            className="min-h-target-primary w-full rounded-button bg-primary font-extrabold px-4 text-label text-on-primary disabled:opacity-60"
          >
            {t('back.done')}
          </button>
        )}
      </div>
    </>
  )
}
