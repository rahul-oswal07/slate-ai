import { act, fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { initI18n } from '../../i18n'
import { LessonAudioPlayer } from './LessonAudioPlayer'

const i18n = initI18n()

/** The browser's audio, driven by the test. */
class FakeAudio {
  static made: FakeAudio[] = []
  currentTime = 0
  onplaying: (() => void) | null = null
  onwaiting: (() => void) | null = null
  onloadedmetadata: (() => void) | null = null
  ontimeupdate: (() => void) | null = null
  onended: (() => void) | null = null
  onerror: (() => void) | null = null
  play = vi.fn<() => Promise<void>>(() => Promise.resolve())
  pause = vi.fn<() => void>()
  url: string
  constructor(url: string) {
    this.url = url
    FakeAudio.made.push(this)
  }
  /** It loads, jumps where it was told to, and plays up to `seconds`. */
  playTo(seconds: number) {
    act(() => {
      this.onloadedmetadata?.()
      this.onplaying?.()
      this.currentTime = seconds
      this.ontimeupdate?.()
    })
  }
}

const last = () => FakeAudio.made.at(-1) as FakeAudio
const slider = () => screen.getByRole('slider', { name: 'How far it has played' })
const button = (name: string) => screen.getByRole('button', { name })

describe('the family pages’ player (T-177)', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
    FakeAudio.made = []
    vi.stubGlobal('Audio', FakeAudio)
    render(
      <LessonAudioPlayer
        teacherName="Shobha"
        audio={{
          segments: [
            { kind: 'disclosure', url: '/d', seconds: 5 },
            { kind: 'script', url: '/s', seconds: 40 },
          ],
          totalSeconds: 45,
          disclosureText: 'A computer voice reads it.',
          transcript: null,
        }}
      />,
    )
  })

  afterEach(() => vi.unstubAllGlobals())

  async function playLessonTo(seconds: number) {
    await userEvent.click(button('Play today’s lesson'))
    last().playTo(5)
    act(() => last().onended?.())
    last().playTo(seconds)
  }

  it('after a drop it says so, and goes on from there when the phone is online again', async () => {
    await playLessonTo(20)
    act(() => last().onerror?.())

    expect(screen.getByRole('alert')).toHaveTextContent('Network dropped. The part you heard is saved.')
    expect(button('Play today’s lesson')).toBeInTheDocument()
    act(() => void window.dispatchEvent(new Event('online')))

    expect(FakeAudio.made.map((a) => a.url)).toEqual(['/d', '/s', '/s'])
    const again = last()
    act(() => again.onloadedmetadata?.())
    expect(again.currentTime).toBe(20)
    expect(slider()).toHaveAttribute('aria-valuetext', '0:25 of 0:45')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('after a drop a tap on Play goes on from there too', async () => {
    await playLessonTo(12)
    act(() => last().onerror?.())
    await userEvent.click(button('Play today’s lesson'))

    act(() => last().onloadedmetadata?.())
    expect([last().url, last().currentTime]).toEqual(['/s', 12])
  })

  it('a pause stays a pause when the phone comes online, also while it loads', async () => {
    await userEvent.click(button('Play today’s lesson'))
    last().play.mockRejectedValueOnce(new DOMException('paused', 'AbortError'))
    await userEvent.click(button('Pause'))
    act(() => void window.dispatchEvent(new Event('online')))

    expect(FakeAudio.made).toHaveLength(1)
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('Back 10 s goes back in the clip, and into the one before', async () => {
    await playLessonTo(30)
    await userEvent.click(button('Back 10 s'))
    expect([FakeAudio.made.length, last().currentTime]).toEqual([2, 20])
    expect(slider()).toHaveAttribute('aria-valuetext', '0:25 of 0:45')

    last().playTo(6)
    await userEvent.click(button('Back 10 s'))
    act(() => last().onloadedmetadata?.())
    expect([last().url, last().currentTime]).toEqual(['/d', 1])
  })

  it('the slider moves it, paused or not, and From the start plays it again', async () => {
    expect(screen.queryByRole('button', { name: 'Back 10 s' })).not.toBeInTheDocument()
    fireEvent.change(slider(), { target: { value: '15' } })
    expect(FakeAudio.made).toHaveLength(0)
    expect(slider()).toHaveAttribute('aria-valuetext', '0:15 of 0:45')

    await userEvent.click(button('Play today’s lesson'))
    act(() => last().onloadedmetadata?.())
    expect([last().url, last().currentTime]).toEqual(['/s', 10])

    await userEvent.click(button('From the start'))
    expect([last().url, last().currentTime]).toEqual(['/d', 0])
    expect(slider()).toHaveAttribute('aria-valuetext', '0:00 of 0:45')
  })

  it('at the end the bar is full and Play starts again', async () => {
    await playLessonTo(40)
    act(() => last().onended?.())
    expect(slider()).toHaveValue('45')

    await userEvent.click(button('Play today’s lesson'))
    expect([FakeAudio.made.length, last().url]).toEqual([3, '/d'])
  })
})
