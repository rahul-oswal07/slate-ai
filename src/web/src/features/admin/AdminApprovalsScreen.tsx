import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { AdminPage, AdminQuery } from './AdminPage'
import { classLabel } from './useAdminRoster'
import { type ApprovalState, type ClassApprovals, useApprovals } from './useApprovals'

/**
 * /admin/approvals (T-155; admin only, D-131): what each class's teacher has approved and what waits for her, so it can
 * be checked without signing in as her. Read only: approving stays hers (guardrail 3).
 */
export function AdminApprovalsScreen() {
  const { t } = useTranslation()
  const approvals = useApprovals()
  return (
    <AdminPage title={t('admin.approvals.title')}>
      <p className="text-body text-ink-muted">{t('admin.approvals.intro')}</p>
      <AdminQuery query={approvals}>
        {(data) => (
          <ul className="flex flex-col gap-3">
            {data.classes.map((cls) => (
              <ClassCard key={cls.id} cls={cls} />
            ))}
          </ul>
        )}
      </AdminQuery>
    </AdminPage>
  )
}

function ClassCard({ cls }: { cls: ClassApprovals }) {
  const { t } = useTranslation()
  const todo = [
    cls.evening.state !== 'approved' && t('admin.approvals.todo.evening'),
    cls.star.state !== 'approved' && t('admin.approvals.todo.star'),
    cls.todays === 'notApproved' && t('admin.approvals.todo.todays'),
    cls.catchUps.waiting > 0 && t('admin.approvals.todo.catchUps', { count: cls.catchUps.waiting }),
  ].filter(Boolean)
  const missing = cls.evening.languages.filter((l) => l.state !== 'approved').map((l) => t(`missed.language.${l.language}`))

  return (
    <li className="flex flex-col gap-3 rounded-card border-[1.5px] border-edge bg-surface p-3">
      <h2 className="text-label">{classLabel(cls)}</h2>
      <p className={`text-body font-bold ${todo.length > 0 ? 'text-error' : 'text-primary-strong'}`}>
        {todo.length > 0 ? t('admin.approvals.todo.list', { items: todo.join(', ') }) : t('admin.approvals.todo.nothing')}
      </p>
      <dl className="flex flex-col gap-2">
        <Item label={t('admin.deliveries.kind.evening')}>
          <Wording state={cls.evening.state} at={cls.evening.at} by={cls.evening.by} />
          {cls.evening.state !== 'approved' && missing.length < cls.evening.languages.length && (
            <span className="text-caption text-ink-muted">
              {t('admin.approvals.missingLanguages', { languages: missing.join(', ') })}
            </span>
          )}
        </Item>
        <Item label={t('admin.deliveries.kind.weeklyStar')}>
          <Wording state={cls.star.state} at={cls.star.at} by={cls.star.by} />
        </Item>
        <Item label={t('admin.deliveries.kind.todays')}>{t(`admin.approvals.todays.${cls.todays}`)}</Item>
        <Item label={t('admin.approvals.catchUps')}>{t('admin.approvals.catchUpCounts', { ...cls.catchUps })}</Item>
      </dl>
    </li>
  )
}

function Item({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex flex-col">
      <dt className="text-caption text-ink-muted">{label}</dt>
      <dd className="flex flex-col text-body">{children}</dd>
    </div>
  )
}

function Wording({ state, at, by }: { state: ApprovalState; at: string | null; by: string | null }) {
  const { t, i18n } = useTranslation()
  if (state === 'notApproved' || !at) {
    return <span>{t('admin.approvals.notApproved')}</span>
  }
  const date = new Date(at).toLocaleDateString(i18n.language, { day: 'numeric', month: 'short', year: 'numeric' })
  return <span>{t(`admin.approvals.${state}`, { date, name: by ?? '' })}</span>
}
