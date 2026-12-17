/**
 * The curriculum last chosen on /admin/lesson-links (T-160), kept in this browser; null is the built-in one. The page
 * falls back to the built-in one when the stored one is no longer published there.
 */
const KEY = 'slate.admin.linksCurriculum'

export function storedLinksCurriculum(): string | null {
  try {
    return localStorage.getItem(KEY)
  } catch {
    return null
  }
}

export function rememberLinksCurriculum(id: string | null) {
  try {
    if (id === null) {
      localStorage.removeItem(KEY)
    } else {
      localStorage.setItem(KEY, id)
    }
  } catch {
    // Storage unavailable (private mode): the page still works and starts from the built-in curriculum.
  }
}
