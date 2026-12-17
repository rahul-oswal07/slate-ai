import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'
import { AdminPage, AdminQuery } from './AdminPage'
import { adminTime } from './useAdmin'
import { type LastAiCall, type PromptsAndModels, usePrompts } from './usePrompts'

/**
 * /admin/prompts (T-159; admin only, D-131): the prompt versions, models and speech settings this server runs, and when
 * each was last used. Read only: prompts change in the repo with an eval, models in the server's settings.
 */
export function PromptsAdminScreen() {
  const { t } = useTranslation()
  const prompts = usePrompts()
  return (
    <AdminPage title={t('admin.prompts.title')}>
      <p className="text-body text-ink-muted">{t('admin.prompts.intro')}</p>
      <AdminQuery query={prompts}>{(data) => <Prompts data={data} />}</AdminQuery>
    </AdminPage>
  )
}

function Prompts({ data }: { data: PromptsAndModels }) {
  const { t } = useTranslation()
  const warnings = [
    data.fakes && t('admin.prompts.fakes'),
    !data.fakes && !data.claudeKeySet && t('admin.prompts.noClaudeKey'),
    !data.fakes && !data.sarvamKeySet && t('admin.prompts.noSarvamKey'),
  ].filter(Boolean)
  return (
    <>
      {warnings.map((warning) => (
        <p key={String(warning)} className="border-l-4 border-l-error bg-error-bg p-3 text-body">
          {warning}
        </p>
      ))}
      <h2 className="text-label">{t('admin.prompts.claude')}</h2>
      <ul className="flex flex-col divide-y divide-divider rounded-card border-[1.5px] border-edge bg-surface">
        {data.prompts.map((prompt) => (
          <Row
            key={prompt.id}
            name={t(`demo.purpose.${prompt.id}`, { defaultValue: prompt.id })}
            about={t(`admin.prompts.about.${prompt.id}`, { defaultValue: '' })}
            settings={[t('demo.ai.prompt', { id: prompt.id, version: prompt.version }), prompt.model]}
            last={prompt.lastCall}
            version={prompt.version}
          />
        ))}
      </ul>
      <h2 className="text-label">{t('admin.prompts.speech')}</h2>
      <ul className="flex flex-col divide-y divide-divider rounded-card border-[1.5px] border-edge bg-surface">
        <Row
          name={t('demo.purpose.stt')}
          about={t('admin.prompts.about.stt')}
          settings={[data.speechToText.model]}
          last={data.speechToText.lastCall}
        />
        <Row
          name={t('demo.purpose.tts')}
          about={t('admin.prompts.about.tts')}
          settings={[data.textToSpeech.model, t('admin.prompts.voice', { voice: data.voice, pace: data.pace })]}
          last={data.textToSpeech.lastCall}
        />
      </ul>
      <Link to="/admin/ai-calls" className="inline-flex min-h-target items-center text-label text-primary-strong underline">
        {t('admin.prompts.allCalls')}
      </Link>
    </>
  )
}

function Row({ name, about, settings, last, version }: {
  name: string
  about: string
  settings: string[]
  last: LastAiCall | null
  version?: number
}) {
  return (
    <li className="flex flex-col gap-1 p-3">
      <span className="text-body font-bold">{name}</span>
      {about && <span className="text-body">{about}</span>}
      <span className="text-caption break-words tabular-nums">{settings.join(' · ')}</span>
      <LastCall last={last} version={version} />
    </li>
  )
}

function LastCall({ last, version }: { last: LastAiCall | null; version?: number }): ReactNode {
  const { t, i18n } = useTranslation()
  if (!last) {
    return <span className="text-caption text-ink-muted">{t('admin.prompts.never')}</span>
  }
  const older = version !== undefined && last.promptVersion !== null && last.promptVersion !== version
  return (
    <span className={`text-caption break-words ${last.result === 'failed' ? 'text-error' : 'text-ink-muted'}`}>
      {t('admin.prompts.last', { when: adminTime(last.at, i18n.language), result: t(`admin.aiCalls.result.${last.result}`) })}
      {last.result !== 'ok' && last.detail && ` (${last.detail})`}
      {older && ` · ${t('admin.prompts.olderVersion', { version: last.promptVersion })}`}
    </span>
  )
}
