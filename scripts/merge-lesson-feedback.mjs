#!/usr/bin/env node
// Adds teachers' corrections of A1 (T-102) to evals/cases/a1-lesson-mapping.json (T-190).
//
//   node scripts/merge-lesson-feedback.mjs --base https://slateai-staging.azurewebsites.net            # dry run
//   node scripts/merge-lesson-feedback.mjs --base https://slateai-staging.azurewebsites.net --apply    # write the file
//   node scripts/merge-lesson-feedback.mjs --file ~/Downloads/a1-lesson-feedback.json --apply          # from the page's Download
//
// Options:
//   --base <url>      read the saved cases from this server, or
//   --file <path>     from the file that Download on /admin/lesson-feedback saves.
//   --from <date>     with --base: lesson days from YYYY-MM-DD on.
//   --apply           write the case file; without it nothing is changed.
//   --accepted        also the cases where A1 was right (by default only its mistakes: edited and replaced).
//   --update          replace a case that is in the file with another answer (she used Change since).
//   --cases <path>    the case file (default evals/cases/a1-lesson-mapping.json).
//
// With --base, admin pages are for a signed-in admin (D-131): put that teacher's phone and PIN in SLATE_ADMIN_PHONE and
// SLATE_ADMIN_PIN. They are sent only to --base, which must be https unless it is this computer, and never printed.
//
// A case holds A1's own summary of her note, never the transcript, audio or a name. Read the new cases before you
// commit them, and run the A1 eval (it costs credits) when you want to know the score with them.
import { readFile, writeFile } from 'node:fs/promises'
import { fileURLToPath } from 'node:url'
import path from 'node:path'
import { format, merge } from './lib/a1-cases.mjs'

const args = process.argv.slice(2)
const flag = (name) => args.includes(name)
const option = (name, fallback) => {
  const i = args.indexOf(name)
  return i >= 0 && args[i + 1] ? args[i + 1] : fallback
}
const stop = (message, code = 1) => {
  console.error(message)
  process.exit(code)
}

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const base = option('--base')?.replace(/\/+$/, '')
const download = option('--file')
const from = option('--from')
const casesPath = path.resolve(option('--cases', path.join(root, 'evals/cases/a1-lesson-mapping.json')))
const apply = flag('--apply')

if (Boolean(base) === Boolean(download)) {
  stop('Usage: node scripts/merge-lesson-feedback.mjs (--base <server url> [--from <date>] | --file <download>) [--apply] [--accepted] [--update] [--cases <path>]', 2)
}

/** The server's saved cases, newest first (at most 500). */
async function fromServer() {
  const { SLATE_ADMIN_PHONE: phone, SLATE_ADMIN_PIN: pin } = process.env
  if (!phone || !pin) stop('Set SLATE_ADMIN_PHONE and SLATE_ADMIN_PIN to the sign-in of a teacher who is an admin on that server.', 2)
  const { protocol, hostname } = new URL(base)
  if (protocol !== 'https:' && !['localhost', '127.0.0.1'].includes(hostname)) stop('--base must be https: the PIN is sent to it.', 2)

  const signIn = await fetch(`${base}/api/auth/pin`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ phone, pin }),
  })
  if (!signIn.ok) stop(`Could not sign in on ${base}: ${signIn.status}`)
  const cookie = signIn.headers.getSetCookie().map((c) => c.split(';')[0]).join('; ')
  const response = await fetch(`${base}/api/admin/lesson-feedback${from ? `?from=${encodeURIComponent(from)}` : ''}`, { headers: { Cookie: cookie } })
  if (!response.ok) stop(`GET ${base}/api/admin/lesson-feedback → ${response.status}`)
  return (await response.json()).cases
}

const saved = base ? await fromServer() : JSON.parse(await readFile(path.resolve(download), 'utf8')).cases
if (!Array.isArray(saved)) stop(`${download} has no "cases": use the file that Download on /admin/lesson-feedback saves.`)

const { file, steps } = merge(JSON.parse(await readFile(casesPath, 'utf8')), saved, { accepted: flag('--accepted'), update: flag('--update') })

const words = {
  added: apply ? 'added' : 'would add',
  updated: apply ? 'updated' : 'would update',
  differs: 'DIFFERS        in the file with another answer (--update replaces it)',
  same: 'already there',
  accepted: 'left out       A1 was right (--accepted adds it)',
  cannotRun: 'left out       the eval cannot run it: no summary, or a lesson from another book',
}
for (const step of steps) console.log(`${step.id.padEnd(34)} ${(step.expected ?? '').padEnd(20)} ${words[step.action]}`)

const count = (action) => steps.filter((s) => s.action === action).length
const changed = count('added') + count('updated')
if (apply && changed > 0) await writeFile(casesPath, format(file))
console.log(
  `\n${apply ? 'Applied' : 'Dry run (add --apply to write)'}: ${count('added')} new, ${count('updated')} updated, ` +
    `${count('same')} already there, ${count('differs')} with another answer, ${count('accepted') + count('cannotRun')} left out. ` +
    `The file has ${file.cases.length} cases.`,
)
