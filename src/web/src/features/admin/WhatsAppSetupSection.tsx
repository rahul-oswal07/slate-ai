import { useId } from 'react'
import { useTranslation } from 'react-i18next'
import { AdminQuery } from './AdminPage'
import { type TemplateLanguage, useTemplateStatuses, useWhatsAppSetup, type WhatsAppSetup } from './useDeliveries'

const SECRETS = [
  ['accessToken', 'accessTokenSet'],
  ['phoneNumberId', 'phoneNumberIdSet'],
  ['appSecret', 'appSecretSet'],
  ['verifyToken', 'verifyTokenSet'],
] as const

/** What is set up for WhatsApp on this server, what each missing setting stops (T-156) and Meta's word on the templates (T-205). Never a secret's value. */
export function WhatsAppSetupSection() {
  const { t } = useTranslation()
  const id = useId()
  const setup = useWhatsAppSetup()
  return (
    <section aria-labelledby={id} className="flex flex-col gap-2 border-t border-divider pt-4">
      <h2 id={id} className="text-label">
        {t('admin.deliveries.setup.title')}
      </h2>
      <AdminQuery query={setup}>{(data) => <Setup setup={data} />}</AdminQuery>
    </section>
  )
}

function Setup({ setup }: { setup: WhatsAppSetup }) {
  const { t, i18n } = useTranslation()
  return (
    <>
      <ul className="flex flex-col divide-y divide-divider rounded-card border-[1.5px] border-edge bg-surface text-body">
        <Line ok={setup.channel === 'whatsapp'}>{t(`admin.deliveries.setup.channel.${setup.channel}`)}</Line>
        {SECRETS.map(([name, key]) => (
          <Line key={name} ok={setup[key]}>
            {t(`admin.deliveries.setup.${name}.${setup[key] ? 'set' : 'missing'}`)}
          </Line>
        ))}
        <Line ok={setup.chatLesson}>{t(`admin.deliveries.setup.chatLesson.${setup.chatLesson ? 'on' : 'off'}`)}</Line>
        <Line ok={setup.lastWebhookAt !== null}>
          {setup.lastWebhookAt
            ? t('admin.deliveries.setup.lastReply', {
                when: new Date(setup.lastWebhookAt).toLocaleString(i18n.language, {
                  dateStyle: 'medium',
                  timeStyle: 'short',
                  timeZone: 'Asia/Kolkata',
                }),
              })
            : t('admin.deliveries.setup.noReply')}
        </Line>
      </ul>
      <Templates setup={setup} />
    </>
  )
}

/** The words for Meta's statuses under `admin.deliveries.setup.status`; another one is shown as Meta writes it. */
const WORDED = new Set(['approved', 'pending', 'rejected', 'paused', 'disabled', 'missing'])
const LANGUAGES = new Set(['en', 'kn', 'te', 'ta', 'hi'])

/** Which languages each message is sent in, with Meta's status beside each once it has answered (T-205). */
function Templates({ setup }: { setup: WhatsAppSetup }) {
  const { t, i18n } = useTranslation()
  const meta = useTemplateStatuses()
  const language = (code: string) => (LANGUAGES.has(code) ? t(`missed.language.${code}`) : code)
  const state = meta.isError ? 'unreachable' : meta.data?.state

  return (
    <>
      <h3 className="text-label">{t('admin.deliveries.setup.templates')}</h3>
      <output className="text-caption text-ink-muted">
        {state === undefined
          ? t('admin.deliveries.setup.meta.asking')
          : state === 'ok' && meta.data
            ? t('admin.deliveries.setup.meta.ok', {
                time: new Date(meta.data.checkedAt).toLocaleTimeString(i18n.language, {
                  hour: 'numeric',
                  minute: '2-digit',
                  timeZone: 'Asia/Kolkata',
                }),
              })
            : t(`admin.deliveries.setup.meta.${state}`)}
      </output>
      <dl className="flex flex-col gap-2">
        {setup.templates.map((template) => {
          const atMeta = meta.data?.templates.find((m) => m.kind === template.kind)?.languages
          return (
            <div key={template.kind} className="flex flex-col">
              <dt className="text-caption text-ink-muted">
                {t(template.kind === 'chatLesson' ? 'admin.deliveries.setup.chatTemplate' : `admin.deliveries.kind.${template.kind}`)}
                {template.name && ` · ${template.name}`}
              </dt>
              {atMeta && atMeta.length > 0 ? (
                atMeta.map((l) => (
                  <dd key={l.language} className={`text-body ${l.problem === 'notApproved' ? 'text-error' : ''}`}>
                    <TemplateStatusText name={language(l.language)} at={l} />
                  </dd>
                ))
              ) : (
                <dd className="text-body">
                  {template.languages.length > 0
                    ? template.languages.map(language).join(', ')
                    : t('admin.deliveries.setup.notSent')}
                </dd>
              )}
            </div>
          )
        })}
      </dl>
      {meta.data && meta.data.others.length > 0 && (
        <p className="text-body">{t('admin.deliveries.setup.others', { names: meta.data.others.join(', ') })}</p>
      )}
    </>
  )
}

/** "Kannada: paused. The app sends it, so these messages fail." */
function TemplateStatusText({ name, at }: { name: string; at: TemplateLanguage }) {
  const { t } = useTranslation()
  const status = WORDED.has(at.status) ? t(`admin.deliveries.setup.status.${at.status}`) : at.status
  return [`${name}: ${status}.`, at.problem && t(`admin.deliveries.setup.problem.${at.problem}`)].filter(Boolean).join(' ')
}

function Line({ ok, children }: { ok: boolean; children: string }) {
  return (
    <li className="flex gap-2 p-3">
      <span aria-hidden="true" className={ok ? 'text-primary-strong' : 'text-ink-muted'}>
        {ok ? '✓' : '○'}
      </span>
      <span>{children}</span>
    </li>
  )
}
