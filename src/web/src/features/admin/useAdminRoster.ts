import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, ApiError } from '../../api/client'
import type { Language } from '../../i18n'
import type { AdminChildren } from './useAdmin'

/** What is wrong with a child's field, as the API names it (T-152); worded under `admin.children.problem`. */
export type RosterProblem = 'rollNo' | 'rollTaken' | 'rollTwice' | 'name' | 'language' | 'phone' | 'phone2'

/** One row of an imported class list, with its line in the file. */
export interface RosterRow {
  line: number
  rollNo: number | null
  name: string
  language: string | null
  phone: string | null
  phone2: string | null
  problems: RosterProblem[]
}

export interface ImportResult {
  saved: number
  rows: RosterRow[]
}

/** The problems of a refused child (400 or 409), or none for another failure. */
export function problemsOf(error: unknown): RosterProblem[] {
  return error instanceof ApiError && (error.status === 400 || error.status === 409)
    ? ((error.body as { problems?: RosterProblem[] } | null)?.problems ?? [])
    : []
}

/** Children, and the classes page's counts of them. */
function useRefreshRoster() {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: ['admin'] })
}

/** "3A · Shobha · Grade 3"; without the name for a class that has none yet. */
export const classLabel = (cls: Pick<AdminChildren['classes'][number], 'name' | 'label'>) => (cls.name ? `${cls.name} · ${cls.label}` : cls.label)

export interface NewChild {
  /** Also the new child's ID, so a retry adds nobody twice. */
  requestId: string
  classId: string
  rollNo: number
  firstName: string
  homeLanguage: Language
  phone: string
  phone2: string
}

export function useAddChild() {
  const refresh = useRefreshRoster()
  return useMutation({
    mutationFn: ({ requestId, classId, ...child }: NewChild) =>
      api<void>(`/api/admin/classes/${encodeURIComponent(classId)}/children`, {
        method: 'POST',
        body: { clientRequestId: requestId, ...child },
      }),
    onSuccess: refresh,
  })
}

/** Name, roll number and class; another class moves the child. */
export function useEditChild() {
  const refresh = useRefreshRoster()
  return useMutation({
    mutationFn: ({ id, ...child }: { id: string; classId: string; rollNo: number; firstName: string }) =>
      api<void>(`/api/admin/children/${encodeURIComponent(id)}`, {
        method: 'PUT',
        body: { clientRequestId: crypto.randomUUID(), ...child },
      }),
    onSuccess: refresh,
  })
}

/** Deletes the child and everything about them (FR-15). */
export function useRemoveChild() {
  const refresh = useRefreshRoster()
  return useMutation({
    mutationFn: ({ classId, id }: { classId: string; id: string }) =>
      api<void>(
        `/api/admin/classes/${encodeURIComponent(classId)}/children/${encodeURIComponent(id)}?clientRequestId=${crypto.randomUUID()}`,
        { method: 'DELETE' },
      ),
    onSuccess: refresh,
  })
}

/** Checks a CSV (`save` false) or adds its children; with `skipProblems` the rows with a problem are left out. */
export function useImportRoster() {
  const refresh = useRefreshRoster()
  return useMutation({
    mutationFn: ({ classId, requestId, ...body }: {
      classId: string
      requestId: string
      csv: string
      save: boolean
      skipProblems: boolean
    }) =>
      api<ImportResult>(`/api/admin/classes/${encodeURIComponent(classId)}/children/import`, {
        method: 'POST',
        body: { clientRequestId: requestId, ...body },
      }),
    onSuccess: (_, { save }) => (save ? refresh() : undefined),
  })
}
