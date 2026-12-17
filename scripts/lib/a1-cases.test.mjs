import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import test from 'node:test'
import { format, merge } from './a1-cases.mjs'

const saved = (over = {}) => ({
  id: 'feedback-2026-12-14-aaaaaaaa', transcript: 'ಕಳೆಯುವಿಕೆ', expected: 'M3.SUB.BORROW', alsoAcceptable: [],
  outcome: 'replaced', confirmedVia: 'picked', matchStatus: 'mapped', matched: ['M3.ADD.CARRY'], confidence: 0.86,
  summaryEn: 'Subtraction', examplesUsed: ['523 - 168'], promptVersion: 3, classId: 'class-a', date: '2026-12-14',
  savedAt: '2026-12-14T06:00:00Z', inEval: true, ...over,
})
const file = { _note: 'drafts', cases: [{ id: 'add-carry', transcript: 'ಸಂಕಲನ', expected: 'M3.ADD.CARRY' }] }
const actions = (result) => result.steps.map((s) => s.action)

test('a correction is added after the cases that are there, with only what the eval needs', () => {
  const { file: merged } = merge(file, [saved({ alsoAcceptable: ['M3.SUB.MAKE'] })])

  assert.deepEqual(merged, {
    _note: 'drafts',
    cases: [file.cases[0], {
      id: 'feedback-2026-12-14-aaaaaaaa', transcript: 'ಕಳೆಯುವಿಕೆ', expected: 'M3.SUB.BORROW', alsoAcceptable: ['M3.SUB.MAKE'],
    }],
  })
  assert.equal(file.cases.length, 1)
})

test('running it twice adds nothing the second time', () => {
  const list = [saved({ id: 'b', transcript: 'ಎರಡು' }), saved({ id: 'a', transcript: 'ಒಂದು' })]
  const once = merge(file, list)
  const twice = merge(once.file, list)

  assert.deepEqual(once.file.cases.map((c) => c.id), ['add-carry', 'a', 'b']) // newest comes first from the server
  assert.equal(format(twice.file), format(once.file))
  assert.deepEqual(actions(twice), ['same', 'same'])
})

test('a match she accepted, and a case the eval cannot run, are left out', () => {
  const list = [
    saved({ id: 'right', outcome: 'accepted' }), saved({ id: 'other-book', inEval: false }), saved({ id: 'no-words', transcript: null }),
  ]

  assert.deepEqual(actions(merge(file, list)), ['cannotRun', 'cannotRun', 'accepted'])
  assert.deepEqual(merge(file, list).file.cases, file.cases)
  assert.deepEqual(merge(file, list, { accepted: true }).file.cases.map((c) => c.id), ['add-carry', 'right'])
})

test('the same words and answer under another id are not added again', () => {
  const list = [saved({ id: 'second' }), saved({ id: 'first' })]

  assert.deepEqual(merge(file, list).file.cases.map((c) => c.id), ['add-carry', 'first'])
})

test('a case she changed since is reported, and replaced only when asked', () => {
  const merged = merge(file, [saved({ alsoAcceptable: ['M3.SUB.MAKE'] })]).file
  const change = [saved({ expected: 'M3.SUB.NOBORROW' })]

  assert.deepEqual(actions(merge(merged, change)), ['differs'])
  assert.equal(merge(merged, change).file.cases[1].expected, 'M3.SUB.BORROW')
  const updated = merge(merged, change, { update: true })
  assert.deepEqual(actions(updated), ['updated'])
  assert.deepEqual(JSON.parse(format(updated.file)).cases[1], {
    id: 'feedback-2026-12-14-aaaaaaaa', transcript: 'ಕಳೆಯುವಿಕೆ', expected: 'M3.SUB.NOBORROW',
  })
})

test('a merge with nothing new leaves the real case file byte for byte as it is', async () => {
  const text = await readFile(new URL('../../evals/cases/a1-lesson-mapping.json', import.meta.url), 'utf8')

  assert.equal(format(merge(JSON.parse(text), []).file), text)
})
