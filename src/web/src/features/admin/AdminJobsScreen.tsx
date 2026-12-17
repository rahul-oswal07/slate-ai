import type { TFunction } from 'i18next'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'
import { AdminPage, AdminQuery } from './AdminPage'
import { adminTime, useAdminChildren } from './useAdmin'
import { classLabel } from './useAdminRoster'
import { type AdminJob, type AdminJobs, type JobOutcome, type Tonight, useJobs, useRunJob } from './useJobs'

/**
 * /admin/jobs (T-162; admin only, D-131): what the background jobs last did and when they run next, where each class's
 * evening messages are tonight, and Run now. Run now is the job's own run, so it can't send anything the 6 pm job
 * wouldn't (guardrail 3).
 */
export function AdminJobsScreen() {
  const { t } = useTranslation()
  const jobs = useJobs()
  return (
    <AdminPage title={t('admin.jobs.title')}>
      <p className="text-body text-ink-muted">{t('admin.jobs.intro')}</p>
      <AdminQuery query={jobs}>{(data) => <Jobs data={data} />}</AdminQuery>
    </AdminPage>
  )
}

function Jobs({ data }: { data: AdminJobs }) {
  const { t } = useTranslation()
  const roster = useAdminChildren()
  const name = (id: string) => {
    const cls = roster.data?.classes.find((c) => c.id === id)
    return cls ? classLabel(cls) : '…'
  }

  return (
    <>
      {(!data.running || data.stuck) && (
        <p role="alert" className="border-l-4 border-l-error bg-error-bg p-3 text-body">
          {t(data.running ? 'admin.jobs.stuck' : 'admin.jobs.off')}
        </p>
      )}
      <section aria-labelledby="tonight" className="flex flex-col gap-2">
        <h2 id="tonight" className="text-body-lg font-semibold">
          {t('admin.jobs.tonight')}
        </h2>
        <ul className="flex flex-col gap-2">
          {data.classes.map(({ classId, tonight }) => (
            <li key={classId} className="flex flex-col gap-1 rounded-card border-[1.5px] border-edge bg-surface p-3">
              <span className="text-label">{name(classId)}</span>
              <TonightText tonight={tonight} />
            </li>
          ))}
        </ul>
      </section>
      <section aria-labelledby="jobs" className="flex flex-col gap-2">
        <h2 id="jobs" className="text-body-lg font-semibold">
          {t('admin.jobs.jobs')}
        </h2>
        <ul className="flex flex-col gap-2">
          {data.jobs.map((job) => (
            <JobCard key={job.job} job={job} />
          ))}
          <li className="flex flex-col gap-1 rounded-card border-[1.5px] border-edge bg-surface p-3">
            <h3 className="text-label">{t('admin.jobs.name.textbooks')}</h3>
            <p className="text-body text-ink-muted">{t('admin.jobs.about.textbooks')}</p>
            <Link to="/admin/curriculum" className="btn-link min-h-target self-start">
              {t('admin.jobs.openCurriculum')}
            </Link>
          </li>
        </ul>
      </section>
    </>
  )
}

function TonightText({ tonight }: { tonight: Tonight }) {
  const { t, i18n } = useTranslation()
  const { state, reason, until, families, sent } = tonight

  return (
    <>
      <p className="text-body">
        {state === 'sent'
          ? t('admin.jobs.state.sent', { count: sent })
          : state === 'goes'
            ? until
              ? t('admin.jobs.state.goesAt', { time: adminTime(until, i18n.language), count: families - sent })
              : t('admin.jobs.state.goesNow', { count: families - sent })
            : state === 'nobody'
              ? t('admin.jobs.state.nobody')
              : t(`admin.jobs.reason.${reason ?? 'noAttendance'}`)}
      </p>
      {state === 'held' && until && (
        <p className="text-caption text-ink-muted">{t('admin.jobs.heldUntil', { time: adminTime(until, i18n.language) })}</p>
      )}
    </>
  )
}

/** "5 sent · 1 class waiting": only what isn't zero. */
function counts(t: TFunction, outcome: JobOutcome) {
  const parts = (['sent', 'held', 'skipped', 'failed'] as const)
    .filter((key) => outcome[key] > 0)
    .map((key) => t(`admin.jobs.count.${key}`, { count: outcome[key] }))
  return parts.length > 0 ? parts.join(' · ') : t('admin.jobs.count.nothing')
}

function JobCard({ job }: { job: AdminJob }) {
  const { t, i18n } = useTranslation()
  const run = useRunJob()
  const name = t(`admin.jobs.name.${job.job}`)

  return (
    <li className="flex flex-col gap-2 rounded-card border-[1.5px] border-edge bg-surface p-3">
      <h3 className="text-label">{name}</h3>
      <p className="text-body text-ink-muted">{t(`admin.jobs.about.${job.job}`)}</p>
      <dl className="flex flex-col gap-1 text-body">
        <div>
          <dt className="text-caption text-ink-muted">{t('admin.jobs.lastRun')}</dt>
          <dd>{job.ranAt ? adminTime(job.ranAt, i18n.language) : t('admin.jobs.never')}</dd>
        </div>
        {job.didAt && (
          <div>
            <dt className="text-caption text-ink-muted">{t('admin.jobs.lastDid')}</dt>
            <dd>
              {adminTime(job.didAt, i18n.language)}: {counts(t, job.last)}
            </dd>
          </div>
        )}
        {job.nextAt && (
          <div>
            <dt className="text-caption text-ink-muted">{t('admin.jobs.nextRun')}</dt>
            <dd>{adminTime(job.nextAt, i18n.language)}</dd>
          </div>
        )}
      </dl>
      <div className="flex flex-wrap items-center gap-3">
        <button
          type="button"
          disabled={!job.due || run.isPending}
          aria-label={t('admin.jobs.runNowFor', { name })}
          onClick={() => run.mutate(job.job)}
          className="btn-secondary w-auto"
        >
          {t('admin.jobs.runNow')}
        </button>
        {!job.due && <span className="text-caption text-ink-muted">{t('admin.jobs.notDue')}</span>}
        {run.data && (
          <output className="text-body">
            {run.data.due ? t('admin.jobs.ran', { counts: counts(t, run.data.outcome) }) : t('admin.jobs.notDue')}
          </output>
        )}
        {run.isError && (
          <span role="alert" className="text-caption text-error">
            {t('admin.jobs.failed')}
          </span>
        )}
      </div>
    </li>
  )
}
