import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, Outlet, useLocation } from 'react-router'
import { useLogout } from '../auth/useLogout'
import { useMe } from '../auth/useMe'

/**
 * Opens the admin pages only for a signed-in admin (D-131: her phone is in the server's `Admin:Phones`). Signed out,
 * it offers the usual sign-in and comes back here afterwards; signed in as anyone else, it says so and offers sign out.
 * The API refuses the admin routes the same way, so this is only what the page shows.
 */
export function AdminGate() {
  const { t } = useTranslation()
  const me = useMe()
  const location = useLocation()
  const { logout, pending } = useLogout()

  // A teacher cached before D-131 has no isAdmin: wait for the server rather than flash "can't open".
  if (me.isPending || (me.data && !me.data.isAdmin && me.isFetching)) {
    return null
  }

  if (me.isError) {
    return (
      <GateFrame title={t('admin.nav.label')}>
        <div role="alert" className="flex flex-col gap-3 border-l-4 border-l-error bg-error-bg p-3 text-body">
          {t('app.loadError')}
          <button type="button" onClick={() => void me.refetch()} className="btn-secondary w-auto self-start">
            {t('common.tryAgain')}
          </button>
        </div>
      </GateFrame>
    )
  }

  if (me.data === null) {
    const next = `${location.pathname}${location.search}`
    return (
      <GateFrame title={t('admin.nav.label')}>
        <p className="text-body">{t('admin.gate.signInLead')}</p>
        <Link to={`/login?next=${encodeURIComponent(next)}`} className="btn-primary w-auto self-start">
          {t('auth.submit')}
        </Link>
      </GateFrame>
    )
  }

  if (!me.data.isAdmin) {
    return (
      <GateFrame title={t('admin.nav.label')}>
        <p className="text-body">{t('admin.gate.notAdmin')}</p>
        <button
          type="button"
          disabled={pending}
          onClick={() => void logout()}
          className="btn-secondary w-auto self-start"
        >
          {t('auth.logout')}
        </button>
      </GateFrame>
    )
  }

  return <Outlet />
}

function GateFrame({ title, children }: { title: string; children: ReactNode }) {
  return (
    <main className="mx-auto flex min-h-dvh max-w-xl flex-col gap-4 bg-canvas px-4 py-6 text-ink">
      <h1 className="text-title">{title}</h1>
      {children}
    </main>
  )
}
