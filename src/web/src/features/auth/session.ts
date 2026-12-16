/** The signed-in teacher, as returned by GET /api/me. */
export type Me = {
  teacherId: string
  displayName: string
  classId: string | null
  setupComplete: boolean
  /** Her recorded greeting (T0 step 1), or null. Missing in a `me` cached before greetings existed. */
  greeting?: Greeting | null
  /** She withdrew her voice consent in Settings (T-172): Today doesn't ask for a greeting again. */
  voiceWithdrawn?: boolean
  /** Only for the demo teacher (T-93): Approve sends at once; Today offers the sample voice note. */
  demo?: DemoFlags | null
  /** For her Profile screen (T-109). The last 4 digits only: the full number never leaves the server. */
  phoneLast4?: string | null
  grade?: number | null
  /** Medium of instruction as a language code, e.g. "kn". */
  medium?: string | null
  /** Her class's main teacher (T-135), for "Shobha's class" in the header; also for a co-teacher. */
  classTeacherName?: string | null
  /**
   * Every class she belongs to (T-115), her default first; `classId`, `grade`, `medium`, `classTeacherName` and `demo`
   * above describe that default. Missing in a `me` cached before T-115. Which one the app shows: `currentClass.ts`.
   */
  classes?: ClassInfo[]
  /** Whether she may open the admin pages (D-131). Missing in a `me` cached before it existed, which reads as no. */
  isAdmin?: boolean
}

/** One of her classes (T-115). */
export type ClassInfo = {
  id: string
  /** The section, e.g. "3A"; empty when the class has none. */
  name: string
  grade: number | null
  /** Medium of instruction as a language code, e.g. "kn". */
  medium: string | null
  /** The class's main teacher, for "Shobha's class". */
  classTeacherName: string | null
  /** Only for the demo class (T-93). */
  demo?: DemoFlags | null
}

/**
 * What the teacher app does differently in the demo class (T-93). `schoolDate`: the admin switch lets her act as a past
 * school day (T-134, D-120); missing in a `me` cached before it existed, which reads as off.
 */
export type DemoFlags = { sampleVoiceNote: boolean; schoolDate?: boolean }

/** Where to play her greeting (`/api/audio/{id}`) and how long it is. */
export type Greeting = { url: string; seconds: number }

/** Who last signed in on this phone, so the next sign-in asks for the PIN only. */
export type RememberedTeacher = { phone: string; displayName: string }

const REMEMBERED_KEY = 'slate.teacher'
const CACHED_ME_KEY = 'slate.me'

function read<T>(key: string, isValid: (value: unknown) => value is T): T | null {
  try {
    const raw = localStorage.getItem(key)
    if (raw === null) {
      return null
    }
    const value: unknown = JSON.parse(raw)
    return isValid(value) ? value : null
  } catch {
    return null
  }
}

function write(key: string, value: unknown) {
  try {
    if (value === null) {
      localStorage.removeItem(key)
    } else {
      localStorage.setItem(key, JSON.stringify(value))
    }
  } catch {
    // Storage unavailable (private mode): the app still works, it just won't remember.
  }
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null
}

function isRemembered(value: unknown): value is RememberedTeacher {
  return isObject(value) && typeof value.phone === 'string' && typeof value.displayName === 'string'
}

function isMe(value: unknown): value is Me {
  return (
    isObject(value) &&
    typeof value.teacherId === 'string' &&
    typeof value.displayName === 'string' &&
    (typeof value.classId === 'string' || value.classId === null) &&
    typeof value.setupComplete === 'boolean'
  )
}

export const loadRemembered = () => read(REMEMBERED_KEY, isRemembered)
export const saveRemembered = (teacher: RememberedTeacher | null) => write(REMEMBERED_KEY, teacher)

/** Last known /api/me, so the app opens offline (NFR-02). */
export const loadCachedMe = () => read(CACHED_ME_KEY, isMe)
export const saveCachedMe = (me: Me | null) => write(CACHED_ME_KEY, me)

/** Digits of a 10-digit Indian mobile number, or null. Mirrors the API's PhoneNumber.Normalise. */
export function normalisePhone(input: string): string | null {
  let digits = input.replace(/\D/g, '')
  if (digits.length === 12 && digits.startsWith('91')) {
    digits = digits.slice(2)
  } else if (digits.length === 11 && digits.startsWith('0')) {
    digits = digits.slice(1)
  }
  return digits.length === 10 ? digits : null
}

export const isPin = (pin: string) => /^\d{4,6}$/.test(pin)

/**
 * Where sign-in goes afterwards when it was opened from an admin page (`/login?next=/admin/…`, D-131). Only an admin
 * path on this site is accepted, so a crafted link can't send her anywhere else.
 */
export function adminNext(next: string | null): string | null {
  return next !== null && /^\/admin(?:[/?#][^\\]*)?$/.test(next) ? next : null
}
