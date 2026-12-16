import { useId, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { ApiError } from '../../api/client'
import { type ImportResult, useImportRoster } from './useAdminRoster'

/**
 * Import a class list from a CSV on /admin/children (T-152): the file is checked first and every row shown with its
 * problems; nothing is saved until Add is tapped, and rows with a problem are only ever left out by choice.
 */
export function ImportRoster({
  classId,
  onDone,
  onCancel,
}: {
  classId: string
  onDone: (saved: number) => void
  onCancel: () => void
}) {
  const { t } = useTranslation()
  const importer = useImportRoster()
  const inputId = useId()
  const [file, setFile] = useState<{ csv: string; requestId: string } | null>(null)
  const [result, setResult] = useState<ImportResult | null>(null)

  const check = async (chosen: File | undefined) => {
    setResult(null)
    if (!chosen) {
      setFile(null)
      return
    }
    const next = { csv: await chosen.text(), requestId: crypto.randomUUID() }
    setFile(next)
    importer.mutate({ classId, ...next, save: false, skipProblems: false }, { onSuccess: setResult })
  }

  const rows = result?.rows ?? []
  const bad = rows.filter((row) => row.problems.length > 0).length
  const good = rows.length - bad

  const add = () => {
    if (file) {
      importer.mutate(
        { classId, ...file, save: true, skipProblems: bad > 0 },
        // 0 saved: the class changed since the check, so the new problems are shown instead.
        { onSuccess: (saved) => (saved.saved > 0 ? onDone(saved.saved) : setResult(saved)) },
      )
    }
  }

  return (
    <div className="flex flex-col gap-3 rounded-card border-[1.5px] border-edge bg-surface p-3">
      <label htmlFor={inputId} className="text-label">
        {t('admin.children.import.file')}
      </label>
      <p id={`${inputId}-hint`} className="text-caption text-ink-muted">
        {t('admin.children.import.hint')}
      </p>
      <input
        id={inputId}
        type="file"
        accept=".csv,text/csv"
        aria-describedby={`${inputId}-hint`}
        onChange={(event) => void check(event.target.files?.[0])}
        className="min-h-target w-full text-body"
      />
      {importer.isError && (
        <p role="alert" className="text-caption text-error">
          {t(
            importer.error instanceof ApiError && importer.error.status === 400
              ? 'admin.children.import.unreadable'
              : 'admin.children.failed',
          )}
        </p>
      )}
      {result && (
        <>
          <output className="text-body font-bold">{t('admin.children.import.summary', { good, bad })}</output>
          <ul className="flex flex-col divide-y divide-divider">
            {rows.map((row) => (
              <li key={row.line} className="flex flex-col py-2">
                <span className="text-body">
                  {[row.rollNo, row.name, row.language && t(`missed.language.${row.language}`), row.phone, row.phone2]
                    .filter(Boolean)
                    .join(' · ')}
                </span>
                {row.problems.map((problem) => (
                  <span key={problem} className="text-caption text-error">
                    {t('admin.children.import.line', { line: row.line, problem: t(`admin.children.problem.${problem}`) })}
                  </span>
                ))}
              </li>
            ))}
          </ul>
        </>
      )}
      <div className="flex gap-2">
        {good > 0 && (
          <button type="button" disabled={importer.isPending} onClick={add} className="btn-primary w-auto flex-1">
            {bad > 0 ? t('admin.children.import.addGood', { good, bad }) : t('admin.children.import.add', { count: good })}
          </button>
        )}
        <button type="button" onClick={onCancel} className="btn-secondary w-auto flex-1">
          {t('common.cancel')}
        </button>
      </div>
    </div>
  )
}
