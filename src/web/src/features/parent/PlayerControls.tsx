import { useTranslation } from 'react-i18next'
import { clock } from './clock'
import type { Player } from './usePlayer'

const BACK_SECONDS = 10

/**
 * Under every player on the family pages (T-177): how far it has played, as a slider that a finger, the keyboard or a
 * screen reader can move; once it has started, Back 10 s and From the start; and what happened when the network dropped.
 */
export function PlayerControls({ player }: { player: Player }) {
  const { t } = useTranslation()
  const { state, elapsed, total, failed } = player
  return (
    <div className="flex w-full flex-col gap-2">
      <div>
        <input
          type="range"
          min={0}
          max={Math.round(total)}
          value={Math.min(Math.round(elapsed), Math.round(total))}
          onChange={(event) => player.seek(Number(event.target.value))}
          aria-label={t('parent.listen.position')}
          aria-valuetext={t('parent.listen.positionOf', { elapsed: clock(elapsed), total: clock(total) })}
          className="min-h-target w-full cursor-pointer accent-primary"
        />
        <p aria-hidden="true" className="flex justify-between text-caption text-ink-muted">
          <span>{clock(elapsed)}</span>
          <span>{clock(total)}</span>
        </p>
      </div>
      {state !== 'idle' && (
        <div className="flex flex-wrap justify-center gap-3">
          <button type="button" onClick={() => player.seek(elapsed - BACK_SECONDS)} className="btn-secondary w-auto">
            {t('parent.listen.back10')}
          </button>
          <button type="button" onClick={player.restart} className="btn-secondary w-auto">
            {t('parent.listen.restart')}
          </button>
        </div>
      )}
      {failed && (
        <p role="alert" className="w-full rounded-md border-l-4 border-l-warning bg-surface p-3 text-body text-ink">
          {t(elapsed > 0 ? 'parent.listen.dropped' : 'parent.listen.error')}
        </p>
      )}
    </div>
  )
}
