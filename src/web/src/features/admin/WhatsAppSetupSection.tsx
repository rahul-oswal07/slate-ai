import { useId } from 'react'
import { useTranslation } from 'react-i18next'
import { AdminQuery } from './AdminPage'
import { useWhatsAppSetup, type WhatsAppSetup } from './useDeliveries'

const SECRETS = [
  ['accessToken', 'accessTokenSet'],
  ['phoneNumberId', 'phoneNumberIdSet'],
  ['appSecret', 'appSecretSet'],
  ['verifyToken', 'verifyTokenSet'],
] as const

/** What is set up for WhatsApp on this server, and what each missing setting stops (T-156). Never a secret's value. */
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
      <h3 className="text-label">{t('admin.deliveries.setup.templates')}</h3>
      <dl className="flex flex-col gap-2">
        {setup.templates.map((template) => (
          <div key={template.kind} className="flex flex-col">
            <dt className="text-caption text-ink-muted">
              {t(template.kind === 'chatLesson' ? 'admin.deliveries.setup.chatTemplate' : `admin.deliveries.kind.${template.kind}`)}
              {template.name && ` · ${template.name}`}
            </dt>
            <dd className="text-body">
              {template.languages.length > 0
                ? template.languages.map((code) => t(`missed.language.${code}`)).join(', ')
                : t('admin.deliveries.setup.notSent')}
            </dd>
          </div>
        ))}
      </dl>
    </>
  )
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
