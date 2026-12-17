import { useTranslation } from 'react-i18next'
import { useSearchParams } from 'react-router'
import { clock } from './clock'
import { LessonAudioPlayer } from './LessonAudioPlayer'
import { HelpControl } from './HelpControl'
import { ParentHeader, StopControl, StoppedView } from './ParentParts'
import { ReasonView } from './ReasonView'
import { RecentLink } from './RecentLessons'
import { TodaysPages } from './TodaysPages'
import type { ParentEvening } from './types'
import { VoiceNote } from './VoiceNote'

/**
 * An evening-message link opened on its own (the demo chat shows it as a bubble, T-18): the text, "Is everything OK?
 * Tell us" (FR-21) and the stop link; with today's message, its step-by-step pages (T-91). The reason page is
 * `?view=reason`, so the phone's Back returns here.
 */
export function EveningView({ token, message }: { token: string; message: ParentEvening }) {
  const { t } = useTranslation()
  const [params, setParams] = useSearchParams()

  if (message.stopped) {
    return <StoppedView token={token} childName={message.childName} />
  }

  if (params.get('view') === 'reason') {
    // Back to where she came from: Done for today's message, the message itself otherwise.
    const back: Record<string, string> = message.todaysMessage ? { step: 'done' } : {}
    return (
      <ReasonView
        token={token}
        message={message}
        onDone={() => setParams(back, { replace: true })}
        onBack={() => setParams(back)}
      />
    )
  }

  const openReason = () => setParams({ view: 'reason' })
  // Today's message she approved (D-91): its own steps; without it, the plain message as before (D-21).
  if (message.todaysMessage) {
    return <TodaysPages token={token} message={{ ...message, todaysMessage: message.todaysMessage }} onReason={openReason} />
  }

  return (
    <>
      {/* The page's one step (T-116): its title in the Back row (no Back on a first step), then the teacher line. */}
      <ParentHeader title={t('parent.evening.step')} subtitle={t('parent.evening.title', { teacher: message.teacherName })} />
      <div className="flex flex-col gap-4 px-4 py-4">
        {message.greeting && (
          <VoiceNote
            url={message.greeting.url}
            seconds={message.greeting.seconds}
            label={t('parent.evening.voice', { teacher: message.teacherName, duration: clock(message.greeting.seconds) })}
          />
        )}
        <p lang={message.language} className="card text-body">
          {message.text}
        </p>
        {message.lessonAudio && <LessonAudioPlayer audio={message.lessonAudio} teacherName={message.teacherName} />}
        {message.reason ? (
          <p className="flex items-center justify-between gap-3 text-body">
            {t('parent.reason.given')}
            <button
              type="button"
              onClick={openReason}
              className="btn-link"
            >
              {t('parent.reason.change')}
            </button>
          </p>
        ) : (
          <button
            type="button"
            onClick={openReason}
            className="btn-secondary"
          >
            {t('parent.reason.entry')}
          </button>
        )}
        <RecentLink />
        <HelpControl token={token} teacherName={message.teacherName} choice={message.help} />
        <StopControl token={token} childName={message.childName} />
      </div>
    </>
  )
}
