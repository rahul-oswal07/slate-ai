import { useTranslation } from 'react-i18next'
import { Icon } from '../../components/Icon'
import { PlayerControls } from './PlayerControls'
import { usePlayer } from './usePlayer'

/**
 * The teacher's own greeting as a voice-note row (P0 evening message, the demo chat): a play button and
 * with a ready-made label ("{teacher} teacher's voice · 0:09"). `url` is the family's token URL, never a
 * teacher-session one.
 */
export function VoiceNote({ url, seconds, label }: { url: string; seconds: number; label: string }) {
  const { t } = useTranslation()
  const player = usePlayer([{ url, seconds }])

  return (
    <div className="card flex flex-col gap-2 p-[14px]">
      <div className="flex items-center gap-3">
        <button
          type="button"
          onClick={player.toggle}
          aria-pressed={player.busy}
          aria-label={t('parent.evening.play')}
          className="btn-hero flex size-12 shrink-0 items-center justify-center rounded-full"
        >
          <Icon name={player.busy ? 'pause' : 'play'} size={22} />
        </button>
        <p className="text-body font-bold">{label}</p>
      </div>
      {/* The greeting is short: the controls come once it plays. */}
      {player.state !== 'idle' && <PlayerControls player={player} />}
    </div>
  )
}
