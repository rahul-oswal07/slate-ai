import { useTranslation } from 'react-i18next'
import { Icon } from '../../components/Icon'
import { clock } from './clock'
import { PlayerControls } from './PlayerControls'
import type { ParentEvening } from './types'
import { usePlayer } from './usePlayer'

/**
 * The evening message's optional lesson audio (T-62), or today's activity steps (T-120): one Play button plays the spoken
 * AI disclosure and then the clip, each from this link's token. Carries the AI label (NFR-08) and the written words (FR-09).
 * `title` names what plays; it defaults to the lesson.
 */
export function LessonAudioPlayer({
  audio,
  teacherName,
  title,
}: {
  audio: NonNullable<ParentEvening['lessonAudio']>
  teacherName: string
  title?: string
}) {
  const { t } = useTranslation()
  const player = usePlayer(audio.segments)
  const { busy, index } = player

  return (
    <section aria-labelledby="lesson-audio-title" className="card flex flex-col gap-3 p-[14px]">
      <div className="flex items-center gap-3">
        <button
          type="button"
          onClick={player.toggle}
          aria-pressed={busy}
          aria-label={busy ? t('parent.listen.pause') : t('parent.evening.lesson.play')}
          className="btn-hero flex size-14 shrink-0 items-center justify-center rounded-full"
        >
          <Icon name={busy ? 'pause' : 'play'} size={26} />
        </button>
        <div className="min-w-0">
          <h2 id="lesson-audio-title" className="text-body font-bold">
            {title ?? t('parent.evening.lesson.title')} · {clock(audio.totalSeconds)}
          </h2>
          <p className="text-caption text-ink-muted">{t('parent.aiLabel', { teacher: teacherName })}</p>
        </div>
      </div>
      <ol className="flex flex-wrap gap-x-2 text-caption text-ink-muted" aria-label={t('parent.listen.parts')}>
        {audio.segments.map((segment, i) => (
          <li key={segment.url} aria-current={busy && i === index ? 'true' : undefined} className={busy && i === index ? 'font-bold text-primary-strong' : ''}>
            {i > 0 && <span aria-hidden="true">· </span>}
            {t(`parent.listen.seg.${segment.kind}`)}
          </li>
        ))}
      </ol>
      <PlayerControls player={player} />
      <details>
        <summary className="cursor-pointer text-caption font-bold text-primary-strong">{t('parent.listen.readWords')}</summary>
        <p className="mt-1 text-body">{audio.disclosureText}</p>
        {audio.transcript && <p className="mt-2 text-body">{audio.transcript}</p>}
      </details>
    </section>
  )
}
