import Dexie, { type EntityTable } from 'dexie'

/** A write waiting to reach the server. `id` is its clientRequestId, so a resend is a no-op (NFR-02). */
export type OutboxItem = {
  id: string
  url: string
  /** Defaults to POST. */
  method?: 'POST' | 'PUT'
  body: unknown
  createdAt: number
  /** A voice note: sent as multipart (`file` + `clientRequestId`) instead of JSON. */
  audio?: { data: ArrayBuffer; type: string; fileName: string }
  /** A photo of the lesson (T-64), sent as the multipart `photo` part, with or without `audio`. */
  photo?: { data: ArrayBuffer; type: string; fileName: string }
  /** The past day the demo teacher acted as when she made it (T-134), or null: it goes as made, whenever it is sent. */
  schoolDate?: string | null
}

/** Her recording, kept on the phone only for playback on T2; deleted once the lesson is confirmed. */
export type Note = { date: string; data: ArrayBuffer; type: string; savedAt: number }

/** Her photo of the page or board (T-64), kept on the phone only; deleted once the lesson is confirmed. */
export type Photo = { date: string; data: ArrayBuffer; type: string; savedAt: number }

/** A write the server refused (4xx other than 401); kept so nothing she did silently disappears. */
export type FailedItem = OutboxItem & { status: number; failedAt: number }

/** Last server answer for a screen, shown when offline. */
export type Snapshot = { key: string; value: unknown; savedAt: number }

/** A family page kept on the phone so it opens without data until its link expires (T-179). Only what the page shows. */
export type FamilyPage = { token: string; page: unknown; expiresAt: number; savedAt: number }

/** A clip on a kept family page. */
export type FamilyClip = { url: string; token: string; data: ArrayBuffer; type: string }

/**
 * A family's answer made without data, waiting to send. `id` is its clientRequestId. Apart from the teacher's outbox: a
 * phone may be used by both.
 */
export type FamilyTap = { id: string; token: string; path: string; body: unknown; createdAt: number }

export const db = new Dexie('slate') as Dexie & {
  outbox: EntityTable<OutboxItem, 'id'>
  failed: EntityTable<FailedItem, 'id'>
  snapshots: EntityTable<Snapshot, 'key'>
  notes: EntityTable<Note, 'date'>
  photos: EntityTable<Photo, 'date'>
  familyPages: EntityTable<FamilyPage, 'token'>
  familyClips: EntityTable<FamilyClip, 'url'>
  familyTaps: EntityTable<FamilyTap, 'id'>
}

db.version(1).stores({
  outbox: 'id, createdAt',
  failed: 'id, failedAt',
  snapshots: 'key',
})

db.version(2).stores({ notes: 'date' })

db.version(3).stores({ photos: 'date' })

db.version(4).stores({ familyPages: 'token, expiresAt', familyClips: 'url, token', familyTaps: 'id, token' })

export async function saveSnapshot(key: string, value: unknown) {
  await db.snapshots.put({ key, value, savedAt: Date.now() })
}
