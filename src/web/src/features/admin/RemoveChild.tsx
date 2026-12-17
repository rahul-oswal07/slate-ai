import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import type { AdminChild } from './useAdmin'
import { useRemoveChild } from './useAdminRoster'

/** Remove a child on /admin/children (T-152): asks first, then everything about them is deleted for good (FR-15). */
export function RemoveChild({ child, classId }: { child: AdminChild; classId: string }) {
  const { t } = useTranslation()
  const remove = useRemoveChild()
  const [confirming, setConfirming] = useState(false)
  const cancelRef = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    if (confirming) {
      cancelRef.current?.focus()
    }
  }, [confirming])

  if (!confirming) {
    return (
      <button
        type="button"
        onClick={() => setConfirming(true)}
        aria-label={t('admin.children.removeFor', { name: child.firstName })}
        className="btn-secondary w-auto"
      >
        {t('admin.children.remove')}
      </button>
    )
  }

  return (
    <div className="flex w-full flex-col gap-2 rounded-card border-l-4 border-l-error bg-error-bg p-3">
      <p className="text-body">{t('admin.children.confirmRemove', { name: child.firstName })}</p>
      {remove.isError && (
        <p role="alert" className="text-caption text-error">
          {t('admin.children.removeFailed')}
        </p>
      )}
      <div className="flex gap-2">
        <button
          type="button"
          disabled={remove.isPending}
          onClick={() => remove.mutate({ classId, id: child.id })}
          className="btn-primary w-auto flex-1"
        >
          {t('admin.children.yesRemove')}
        </button>
        <button
          ref={cancelRef}
          type="button"
          onClick={() => {
            remove.reset()
            setConfirming(false)
          }}
          className="btn-secondary w-auto flex-1"
        >
          {t('common.cancel')}
        </button>
      </div>
    </div>
  )
}
