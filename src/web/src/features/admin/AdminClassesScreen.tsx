import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'
import { AdminPage, AdminQuery } from './AdminPage'
import { ClassFormFields } from './ClassFormFields'
import { type AdminClass, type AdminClasses, useAdminClasses, useDeleteClass } from './useAdminClasses'
import { versionTitle } from './useCurricula'

/**
 * /admin/classes (T-150; admin only, D-131): every class with its teachers; a new class, its name, medium and who can
 * open it. A teacher left out can't open the class from her next request. Only an empty class can be deleted.
 */
export function AdminClassesScreen() {
  const { t } = useTranslation()
  const classes = useAdminClasses()
  return (
    <AdminPage title={t('admin.classes.title')}>
      <AdminQuery query={classes}>{(data) => <Classes data={data} />}</AdminQuery>
    </AdminPage>
  )
}

function Classes({ data }: { data: AdminClasses }) {
  const { t } = useTranslation()
  const [adding, setAdding] = useState(false)
  return (
    <>
      <p className="text-body text-ink-muted">{t('admin.classes.intro')}</p>
      {adding ? (
        <section
          aria-label={t('admin.classes.new')}
          className="rounded-card border-[1.5px] border-edge bg-surface p-3"
        >
          <ClassFormFields
            cls={null}
            teachers={data.teachers}
            onDone={() => setAdding(false)}
            onCancel={() => setAdding(false)}
          />
        </section>
      ) : (
        <button type="button" onClick={() => setAdding(true)} className="btn-primary w-auto self-start">
          {t('admin.classes.new')}
        </button>
      )}
      <ul className="flex flex-col gap-3">
        {data.classes.map((cls) => (
          <ClassCard key={cls.id} cls={cls} teachers={data.teachers} />
        ))}
      </ul>
    </>
  )
}

function ClassCard({ cls, teachers }: { cls: AdminClass; teachers: AdminClasses['teachers'] }) {
  const { t } = useTranslation()
  const remove = useDeleteClass()
  const [mode, setMode] = useState<'view' | 'edit' | 'delete'>('view')
  const [saved, setSaved] = useState(false)
  const name = cls.name || t('admin.classes.noName')

  return (
    <li className="flex flex-col gap-2 rounded-card border-[1.5px] border-edge bg-surface p-3">
      <h2 className="text-label">{name}</h2>
      {mode === 'edit' ? (
        <ClassFormFields
          cls={cls}
          teachers={teachers}
          onDone={() => {
            setMode('view')
            setSaved(true)
          }}
          onCancel={() => setMode('view')}
        />
      ) : (
        <>
          <p className="text-body">
            {t('profile.classValue', { grade: cls.grade, medium: t(`missed.language.${cls.medium}`) })}
          </p>
          <p className="text-body">{t('admin.classes.childCount', { count: cls.children })}</p>
          <p className="text-body">
            {t('admin.classes.teacherList', {
              names: cls.teachers
                .map((teacher) => (teacher.main ? t('admin.classes.mainMark', { name: teacher.name }) : teacher.name))
                .join(', '),
            })}
          </p>
          <p className="text-body">
            {t('admin.classes.curriculum', { title: cls.curriculumTitle ? versionTitle(t, { title: cls.curriculumTitle, version: cls.curriculumVersion }) : t('admin.classes.builtIn') })}{' '}
            <Link
              to="/admin/curriculum"
              aria-label={t('admin.classes.changeCurriculumFor', { name })}
              className="font-bold text-primary-strong underline"
            >
              {t('admin.classes.changeCurriculum')}
            </Link>
          </p>
          {saved && <output className="text-caption text-primary-strong">{t('admin.classes.saved')}</output>}
          {mode === 'delete' ? (
            <div className="flex flex-col gap-2 rounded-card border-l-4 border-l-error bg-error-bg p-3">
              <p className="text-body">{t('admin.classes.confirmDelete', { name })}</p>
              {remove.isError && (
                <p role="alert" className="text-caption text-error">
                  {t('admin.classes.error.delete')}
                </p>
              )}
              <div className="flex gap-2">
                <button
                  type="button"
                  disabled={remove.isPending}
                  onClick={() => remove.mutate(cls.id)}
                  className="btn-primary w-auto flex-1"
                >
                  {t('admin.classes.yesDelete')}
                </button>
                <button type="button" onClick={() => setMode('view')} className="btn-secondary w-auto flex-1">
                  {t('common.cancel')}
                </button>
              </div>
            </div>
          ) : (
            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                onClick={() => {
                  setSaved(false)
                  setMode('edit')
                }}
                aria-label={t('admin.classes.editFor', { name })}
                className="btn-secondary w-auto"
              >
                {t('admin.classes.edit')}
              </button>
              {cls.canDelete && (
                <button
                  type="button"
                  onClick={() => {
                    remove.reset()
                    setMode('delete')
                  }}
                  aria-label={t('admin.classes.deleteFor', { name })}
                  className="btn-secondary w-auto"
                >
                  {t('admin.classes.delete')}
                </button>
              )}
            </div>
          )}
        </>
      )}
    </li>
  )
}
