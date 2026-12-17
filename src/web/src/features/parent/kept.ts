import { api, ApiError, NetworkError } from '../../api/client'
import { db, type FamilyTap } from '../../offline/db'
import type { ParentCatchUp, ParentEvening, ParentWeeklyStar } from './types'

/**
 * What a family's phone keeps so an opened page works without data (T-179, D-138): the page as the API sent it, its
 * clips, and answers waiting to send. All of it goes when the link expires, the link stops opening or the family stops
 * messages. A phone that can't store anything simply works as before: online only.
 */
type Page = ParentCatchUp | ParentEvening | ParentWeeklyStar

/** Kept clips as object URLs, so a player can start one in the same tap (phones refuse a later start). */
const clips = new Map<string, string>()

/** Where to play a clip from: the phone when it is kept, else the network. */
export const clipUrl = (url: string) => clips.get(url) ?? url

const tables = [db.familyPages, db.familyClips, db.familyTaps]

/** Storage can be full, or off in a private window: the page must still open. */
async function quietly<T>(work: () => Promise<T>, otherwise: T): Promise<T> {
  try {
    return await work()
  } catch {
    return otherwise
  }
}

function unload(urls: string[]) {
  for (const url of urls) {
    const object = clips.get(url)
    clips.delete(url)
    if (object) {
      URL.revokeObjectURL(object)
    }
  }
}

/** Removes everything kept for a link. */
export function forget(token: string) {
  return quietly(async () => {
    const urls = await db.familyClips.where('token').equals(token).primaryKeys()
    await db.transaction('rw', tables, async () => {
      await db.familyPages.delete(token)
      await db.familyClips.where('token').equals(token).delete()
      await db.familyTaps.where('token').equals(token).delete()
    })
    unload(urls)
  }, undefined)
}

/** Removes what is kept for every link that has expired; run whenever the app opens. */
export function forgetExpired(now = Date.now()) {
  return quietly(async () => {
    for (const token of await db.familyPages.where('expiresAt').belowOrEqual(now).primaryKeys()) {
      await forget(token)
    }
  }, undefined)
}

/** Keeps the page as last seen; a stopped one is removed instead. */
export async function keepPage(token: string, page: Page) {
  const expiresAt = Date.parse(page.expiresAt ?? '')
  if (page.stopped) {
    await forget(token)
  } else if (expiresAt > Date.now()) {
    await quietly(() => db.familyPages.put({ token, page, expiresAt, savedAt: Date.now() }), token)
  }
}

/** The kept page, or null when there is none or its link has expired. */
export async function keptPage(token: string): Promise<Page | null> {
  await forgetExpired()
  const kept = await quietly(() => db.familyPages.get(token), undefined)
  return kept ? (kept.page as Page) : null
}

function clipUrls(page: Page): string[] {
  const audio =
    page.kind === 'catchUp'
      ? [page.audio]
      : page.kind === 'evening'
        ? [page.lessonAudio, page.activityAudio]
        : []
  const greeting = page.kind === 'evening' && page.greeting ? [page.greeting.url] : []
  return [...new Set([...greeting, ...audio.flatMap((a) => a?.segments.map((s) => s.url) ?? [])])]
}

/** Makes the kept clips of a page ready to play. */
export function loadClips(token: string) {
  return quietly(async () => {
    for (const clip of await db.familyClips.where('token').equals(token).toArray()) {
      if (!clips.has(clip.url)) {
        clips.set(clip.url, URL.createObjectURL(new Blob([clip.data], { type: clip.type })))
      }
    }
  }, undefined)
}

/** Links whose clips are downloading now: a second look at the page must not fetch them twice. */
const downloading = new Set<string>()

/** Downloads the clips of a page that aren't kept yet, one at a time, and drops those it no longer has. */
export async function keepClips(token: string, page: Page) {
  if (downloading.has(token)) {
    return
  }
  downloading.add(token)
  await quietly(async () => {
    const wanted = clipUrls(page)
    const had = await db.familyClips.where('token').equals(token).primaryKeys()
    const gone = had.filter((url) => !wanted.includes(url))
    await db.familyClips.bulkDelete(gone)
    unload(gone)
    for (const url of wanted.filter((u) => !had.includes(u))) {
      const response = await fetch(url, { credentials: 'same-origin' })
      if (!response.ok) {
        continue
      }
      const clip = { url, token, data: await response.arrayBuffer(), type: response.headers.get('Content-Type') ?? '' }
      await db.transaction('rw', db.familyPages, db.familyClips, async () => {
        // They may have stopped messages while it was downloading.
        if (await db.familyPages.get(token)) {
          await db.familyClips.put(clip)
        }
      })
    }
    await loadClips(token)
  }, undefined)
  downloading.delete(token)
}

/** Answers where only the latest matters: an earlier one still waiting is replaced. */
const LATEST_ONLY = ['reason', 'helpful', 'help']

async function wait(tap: Omit<FamilyTap, 'createdAt'>): Promise<boolean> {
  return quietly(
    () =>
      db.transaction('rw', db.familyPages, db.familyTaps, async () => {
        // Only with the page: they are removed together.
        if (!(await db.familyPages.get(tap.token))) {
          return false
        }
        if (LATEST_ONLY.includes(tap.path)) {
          await db.familyTaps.where('token').equals(tap.token).and((t) => t.path === tap.path).delete()
        }
        const last = await db.familyTaps.where('token').equals(tap.token).toArray()
        // After the ones before it, even when the phone's clock was put back.
        await db.familyTaps.put({ ...tap, createdAt: Math.max(Date.now(), ...last.map((t) => t.createdAt + 1)) })
        return true
      }),
    false,
  )
}

let sending: Promise<void> | null = null

/** Sends the answers waiting for a link, in the order they were made. Throws when one couldn't go; it and the rest wait. */
export async function sendWaiting(token: string) {
  // One run at a time, so two can't send the first and second try out of order.
  while (sending) {
    await sending.catch(() => {})
  }
  sending = (async () => {
    const taps = await quietly(() => db.familyTaps.where('token').equals(token).sortBy('createdAt'), [])
    for (const tap of taps) {
      try {
        await api(`/api/p/${token}/${tap.path}`, { method: 'POST', body: tap.body })
      } catch (error) {
        // Refused for good (expired, stopped, both tries used on another phone): the server's page is the truth.
        if (!(error instanceof ApiError && [400, 404, 409, 410].includes(error.status))) {
          throw error
        }
      }
      await db.familyTaps.delete(tap.id)
    }
  })()
  try {
    await sending
  } finally {
    sending = null
  }
}

/**
 * Sends one answer, after any still waiting. Without a network it waits on the phone and `offline` is what the page shows
 * meanwhile, marked `waiting`; when nothing can be kept, the failure is the caller's to show.
 */
export async function sendTap<T extends object>(
  token: string,
  path: string,
  body: { clientRequestId: string } & Record<string, unknown>,
  offline: T,
): Promise<T & { waiting?: boolean }> {
  try {
    await sendWaiting(token)
    return await api<T>(`/api/p/${token}/${path}`, { method: 'POST', body })
  } catch (error) {
    if (error instanceof NetworkError && (await wait({ id: body.clientRequestId, token, path, body }))) {
      return { ...offline, waiting: true }
    }
    throw error
  }
}
