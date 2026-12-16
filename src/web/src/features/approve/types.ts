import type { SectionKind } from './sectionKinds'

export type PackageStatus = 'generating' | 'ready' | 'needsReview' | 'approved' | 'sent' | 'failed'

/** `reasonKn` (D-76): A2's reason in Kannada; missing on rule choices and catch-ups made before prompt v2. */
export type CompressionItem = { id: string; reason: string | null; reasonKn?: string | null }

export type AssignedChild = {
  childId: string
  firstName: string
  sent: boolean
  reachable: boolean
  missedCompetencyIds: string[]
  rationale: { targets: CompressionItem[]; dropped: CompressionItem[]; source: 'ai' | 'rule'; verdict: string }
}

export type AudioSegment = { kind: 'greeting' | 'disclosure' | 'script'; url: string; seconds: number }

export type CatchUpPackage = {
  id: string
  language: 'kn' | 'te' | 'ta' | 'en' | 'hi'
  targetCompetencyIds: string[]
  status: PackageStatus
  scriptVersion: number
  verdict: string | null
  script: string | null
  keyWordsKn: string[]
  glossKn: string | null
  glossEn: string | null
  /** `question`: the numbers code chose; `instruction` and `objectOption`: A3's words, or hers (T-103). */
  activity: { question: string; instruction: string | null; objectOption?: string | null }
  check: { competencyId: string; question: string; options: number[]; correctIndex: number; prompt: string | null }
  children: AssignedChild[]
  review: { passed: boolean; attempts: number; checks: { name: string; passed: boolean; detail: string }[] } | null
  audio: { segments: AudioSegment[]; totalSeconds: number; totalBytes: number; disclosureText: string } | null
  familiesSent: number
  familiesReachable: number
  approvedAt: string | null
  sentAt: string | null
  /** The lesson's video link from the admin page, put in by code (T-103). */
  video: { url: string; removed: boolean } | null
  /** Her note as she typed it (T-103); null until she adds one. */
  note: { text: string; removed: boolean } | null
  /** Sections she removed: not sent. */
  removed: SectionKind[]
  /** The script or the activity's words are hers (T-103). */
  edited: boolean
}

export type CatchUpWeek = { weekOf: string; packages: CatchUpPackage[] }

/** What happened to each one of "Approve the N you checked" (T-166). */
export type TickedResult = 'approved' | 'changed' | 'notReady' | 'notFound'

export type ApproveTogether = {
  results: { packageId: string; result: TickedResult }[]
  packages: CatchUpPackage[]
}
