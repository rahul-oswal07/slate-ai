// Merging teachers' corrections into evals/cases/a1-lesson-mapping.json (T-190). Pure: no files, no network.

/** A1 was wrong, so these are worth running again. An `accepted` case only says it was right once. */
export const CORRECTIONS = ['edited', 'replaced']

/** What a case keeps: the words A1 gets and the lessons she confirmed. No class, date or name (guardrail 1). */
export function toCase({ id, transcript, expected, alsoAcceptable = [] }) {
  return { id, transcript, expected, ...(alsoAcceptable.length > 0 && { alsoAcceptable }) }
}

/** Two cases ask and expect the same thing (whatever else a person added to the one in the file). */
function same(a, b) {
  return JSON.stringify(toCase(a)) === JSON.stringify(toCase(b))
}

/**
 * The file with the new cases added at the end, and what happened to each saved case. The file's own cases keep their
 * order and their text, so running it again changes nothing.
 *
 * - `added`: new.
 * - `updated` / `differs`: in the file with another answer, because she used Change since (or someone edited the file).
 *   Only `update` replaces it.
 * - `same`: already there, by ID, or the same words under another ID.
 * - `accepted`: A1 was right; left out unless `accepted` is on.
 * - `cannotRun`: no summary, or a lesson that isn't in the built-in curriculum the eval maps to.
 */
export function merge(file, saved, { accepted = false, update = false } = {}) {
  const cases = [...file.cases]
  const steps = []
  // Oldest first, so the file reads in the order she taught.
  for (const one of [...saved].reverse()) {
    const step = (action) => steps.push({ id: one.id, outcome: one.outcome, expected: one.expected, action })
    const at = cases.findIndex((c) => c.id === one.id)
    if (one.inEval === false || !one.transcript) step('cannotRun')
    else if (at >= 0 && same(cases[at], one)) step('same')
    else if (at >= 0) {
      if (update) cases[at] = { ...cases[at], alsoAcceptable: undefined, ...toCase(one) }
      step(update ? 'updated' : 'differs')
    } else if (!accepted && !CORRECTIONS.includes(one.outcome)) step('accepted')
    else if (cases.some((c) => same({ ...c, id: one.id }, one))) step('same')
    else {
      cases.push(toCase(one))
      step('added')
    }
  }
  return { file: { ...file, cases }, steps }
}

/** The case file's text, as the repository has it. */
export const format = (file) => `${JSON.stringify(file, null, 2)}\n`
