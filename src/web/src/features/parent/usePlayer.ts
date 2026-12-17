import { useEffect, useRef, useState } from 'react'
import { clipUrl } from './kept'
import type { ListenState } from './listenLabel'

export interface PlayerSegment {
  url: string
  seconds: number
}

export type Player = ReturnType<typeof usePlayer>

/**
 * Plays clips one after another as one recording (T-177): the family pages' greeting, lesson and steps. It remembers
 * where it is, so after a dropped download it goes on from there, by itself once the phone is online again or on the next
 * tap; the browser then asks only for the rest of the clip (a range request).
 */
export function usePlayer(segments: PlayerSegment[]) {
  const offsets = segments.map((_, i) => segments.slice(0, i).reduce((sum, s) => sum + s.seconds, 0))
  const total = segments.reduce((sum, s) => sum + s.seconds, 0)
  const audio = useRef<HTMLAudioElement | null>(null)
  /** Where it is: the clip and the seconds into it. */
  const at = useRef({ index: 0, seconds: 0 })
  /** They pressed play and haven't paused: a drop may then go on by itself. */
  const wanted = useRef(false)
  const [state, setState] = useState<ListenState>('idle')
  const [index, setIndex] = useState(0)
  const [elapsed, setElapsed] = useState(0)
  const [failed, setFailed] = useState(false)

  function release() {
    const element = audio.current
    audio.current = null
    if (element) {
      // A clip let go must not report back: its late error or end would belong to the next one.
      element.onplaying = element.onwaiting = element.ontimeupdate = element.onended = element.onerror = null
      element.onloadedmetadata = null
      element.pause()
    }
  }

  useEffect(() => release, [])

  function moveTo(i: number, seconds: number) {
    at.current = { index: i, seconds }
    setIndex(i)
    setElapsed((offsets[i] ?? 0) + seconds)
  }

  function start(element: HTMLAudioElement) {
    element.play().catch(() => {
      // Pausing while it loads also rejects: that isn't a failure.
      if (audio.current === element && wanted.current) {
        drop()
      }
    })
  }

  function drop() {
    setFailed(true)
    setState('paused')
  }

  function playAt(i: number, seconds: number) {
    release()
    setFailed(false)
    const segment = segments[i]
    if (!segment) {
      wanted.current = false
      at.current = { index: 0, seconds: 0 }
      setIndex(0)
      setElapsed(total)
      setState('ended')
      return
    }
    const element = new Audio(clipUrl(segment.url))
    let from = seconds
    element.onloadedmetadata = () => {
      if (from > 0) {
        element.currentTime = from
      }
    }
    element.onplaying = () => setState('playing')
    element.onwaiting = () => setState((current) => (current === 'playing' ? 'loading' : current))
    element.ontimeupdate = () => {
      // Until it has jumped to where they were, its own time is still the clip's start.
      if (element.currentTime >= from - 1) {
        from = 0
        moveTo(i, element.currentTime)
      }
    }
    element.onended = () => playAt(i + 1, 0)
    element.onerror = drop
    audio.current = element
    moveTo(i, seconds)
    setState((current) => (current === 'playing' ? 'playing' : 'loading'))
    start(element)
  }

  /** Goes on from where it is: the same clip if it is still good, else that clip again from there. */
  function resume() {
    wanted.current = true
    if (audio.current && !failed) {
      setState('playing')
      start(audio.current)
    } else {
      playAt(at.current.index, at.current.seconds)
    }
  }

  function pause() {
    wanted.current = false
    audio.current?.pause()
    setState('paused')
  }

  function seek(seconds: number) {
    const target = Math.min(Math.max(seconds, 0), total)
    const i = Math.max(0, offsets.filter((offset) => offset <= target).length - 1)
    const within = target - (offsets[i] ?? 0)
    if (audio.current && !failed && at.current.index === i) {
      audio.current.currentTime = within
      moveTo(i, within)
    } else if (wanted.current) {
      playAt(i, within)
    } else {
      release()
      setFailed(false)
      moveTo(i, within)
      setState('paused')
    }
  }

  // No list of dependencies: it must see where the player is now, and adding a listener is cheap.
  useEffect(() => {
    const backOnline = () => {
      if (wanted.current && (failed || state === 'loading')) {
        playAt(at.current.index, at.current.seconds)
      }
    }
    window.addEventListener('online', backOnline)
    return () => window.removeEventListener('online', backOnline)
  })

  const busy = state === 'playing' || state === 'loading'
  return {
    state,
    /** Playing, or about to: the button then pauses. */
    busy,
    index,
    elapsed,
    total,
    failed,
    toggle: () => (busy ? pause() : resume()),
    seek,
    restart: () => {
      wanted.current = true
      playAt(0, 0)
    },
  }
}
