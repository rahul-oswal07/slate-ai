using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Attendance;

namespace SlateAi.Api.Features.Delivery;

/// <summary>
/// Sends over WhatsApp only to the number saved on the admin page (T-118, D-110; no server setting since D-114). A family
/// without one is skipped and keeps the demo chat. On the Cloud API test number Meta delivers only to registered phones. Step 1 of T-40: an approved template
/// whose URL button opens the parent page, where the greeting, lesson audio and catch-up already play. Each kind goes as
/// its approved template (T-104, D-98); a kind or language without one is skipped (<c>no-template</c>), as is the plain
/// evening message until its factual template is approved (D-107).
/// </summary>
public sealed class WhatsAppChannel(WhatsAppClient client, IOptions<WhatsAppOptions> options, TimeProvider clock) : IParentChannel
{
    public string Name => DeliveryChannels.WhatsApp;

    public async Task<ChannelResult> SendAsync(DeliveryMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (message.Phone is not { Length: > 0 } number)
        {
            return ChannelResult.Skipped("no-recipient");
        }

        var template = message.Kind switch
        {
            DeliveryKinds.Todays => settings.Todays,
            DeliveryKinds.CatchUp => settings.CatchUp,
            DeliveryKinds.WeeklyStar => settings.WeeklyStar,
            _ => settings.Evening,
        };
        if (string.IsNullOrWhiteSpace(template.Name) || !template.Languages.TryGetValue(message.Language, out var language))
        {
            return ChannelResult.Skipped("no-template");
        }

        // Code couldn't fill the template (a lesson not in Nalikali, a name missing in this language): send nothing
        // rather than a half-filled or wrong message.
        if (message.Parameters.Count == 0)
        {
            return ChannelResult.Skipped("no-values");
        }

        if (template.WordingVersion is { } version && message.WordingVersion != version)
        {
            return ChannelResult.Skipped("wording-version");
        }

        // Step 2 (T-106), when switched on: the same values as todays_lesson_chat_v1, whose "Send it here" brings the
        // lesson into the chat. A language the chat template lacks keeps the link template.
        if (message.Kind == DeliveryKinds.Todays
            && settings.ChatLesson is { Enabled: true, Template: { Name.Length: > 0 } chat }
            && chat.Languages.TryGetValue(message.Language, out var chatLanguage))
        {
            return Priced(chat, await client.SendTemplateAsync(
                number, chat.Name, chatLanguage, message.Parameters, message.Token, cancellationToken,
                quickReplyPayload: ChatReplyIds.ForLesson(message.Token), deliveryId: message.DeliveryId));
        }

        return Priced(template, await client.SendTemplateAsync(
            number, template.Name, language, message.Parameters, message.Token, cancellationToken, deliveryId: message.DeliveryId));

        ChannelResult Priced(WhatsAppTemplate sent, ChannelResult result) => result.Outcome == DeliveryStatus.Sent
            ? result with { Price = MessagePrices.For(settings.Prices, sent.Category, number, SchoolClock.Today(clock)) }
            : result;
    }
}
