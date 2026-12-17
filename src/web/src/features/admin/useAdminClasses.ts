import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'

/** One class on the admin classes page (T-150). */
export interface AdminClass {
  id: string
  /** "3A"; empty for a class that has none yet. */
  name: string
  grade: number
  medium: string
  /** The published curriculum it follows; null: the built-in one. */
  curriculumTitle: string | null
  /** Its version (T-161); absent from a response cached before it existed. */
  curriculumVersion?: number | null
  children: number
  /** Only while it has no children and nothing recorded. */
  canDelete: boolean
  /** Main teacher first. */
  teachers: { id: string; name: string; main: boolean }[]
}

export interface AdminClasses {
  classes: AdminClass[]
  /** Every teacher who can be given a class. */
  teachers: { id: string; name: string }[]
}

/** What the class form saves; the grade only for a new class. */
export interface ClassForm {
  name: string
  grade: number
  medium: string
  teacherIds: string[]
  mainTeacherId: string
}

const queryKey = ['admin', 'classes']

export function useAdminClasses() {
  return useQuery({ queryKey, queryFn: () => api<AdminClasses>('/api/admin/classes'), retry: false })
}

/** Creates a class (`id` null) or saves one. `requestId` stays the same while the same form is retried. */
export function useSaveClass() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, requestId, form }: { id: string | null; requestId: string; form: ClassForm }) => {
      const { grade, ...rest } = form
      return id === null
        ? api<AdminClasses>('/api/admin/classes', { method: 'POST', body: { clientRequestId: requestId, grade, ...rest } })
        : api<AdminClasses>(`/api/admin/classes/${encodeURIComponent(id)}`, {
            method: 'PUT',
            body: { clientRequestId: requestId, ...rest },
          })
    },
    onSuccess: (data) => queryClient.setQueryData(queryKey, data),
  })
}

/** Deletes an empty class. */
export function useDeleteClass() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      api<AdminClasses>(`/api/admin/classes/${encodeURIComponent(id)}?clientRequestId=${crypto.randomUUID()}`, {
        method: 'DELETE',
      }),
    onSuccess: (data) => queryClient.setQueryData(queryKey, data),
  })
}
