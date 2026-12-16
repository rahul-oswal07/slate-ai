using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using SlateAi.Api.Features.Attendance;

namespace SlateAi.Api.Features.Jobs;

/// <summary>Sends the team an email (T-201, D-137).</summary>
public interface IAlertSender
{
    /// <summary>True when the mail server took it. Never throws for a failure.</summary>
    Task<bool> SendAsync(string subject, string body, CancellationToken cancellationToken);
}

/// <summary>Over any SMTP server with TLS. Logs the error's kind only: its text can hold an address.</summary>
public sealed class SmtpAlertSender(IOptions<AlertOptions> options, ILogger<SmtpAlertSender> logger) : IAlertSender
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    public async Task<bool> SendAsync(string subject, string body, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Limit);
        try
        {
            using var message = new MailMessage { From = new MailAddress(settings.From), Subject = subject, Body = body };
            settings.To.ForEach(message.To.Add);
            using var client = new SmtpClient(settings.Smtp.Host, settings.Smtp.Port) { EnableSsl = true };
            if (settings.Smtp.User.Length > 0)
            {
                client.Credentials = new NetworkCredential(settings.Smtp.User, settings.Smtp.Password);
            }

            await client.SendMailAsync(message, limit.Token);
            return true;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Alert email failed: {Error} {Status}", e.GetType().Name, (e as SmtpException)?.StatusCode);
            return false;
        }
    }
}

/// <summary>
/// Looks at the evening's sends after each run of the jobs and tells the team once if they fail (T-201). It only reads
/// the outbox and the plan, so it can't send or hold anything to a family.
/// </summary>
public sealed class SendAlertService(
    ISendAlertStore store,
    TonightReader tonight,
    IAlertSender sender,
    IOptions<AlertOptions> options,
    TimeProvider clock,
    ILogger<SendAlertService> logger)
{
    public const int MaxEmailTries = 3;

    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = SchoolClock.DateOf(now);
        var settings = options.Value;
        var raised = (await store.GetSinceAsync(today, cancellationToken)).Where(a => a.Date == today).ToList();

        // The plan is only needed once nothing has gone by that time, and only until that has been said.
        var day = await store.GetDayAsync(today, cancellationToken);
        var evening = new EveningSends(0, 0);
        if (day.Sent + day.Waiting + day.Failed == 0
            && now >= SchoolClock.At(today, settings.NothingSentBy)
            && raised.All(a => a.Kind != SendAlertKind.NothingSent))
        {
            var classes = await tonight.GetAsync(today, now, cancellationToken);
            evening = new EveningSends(
                // The job has just run, so a class that still "goes on the next run" should have gone on this one.
                classes.Where(c => c.Tonight is { State: TonightState.Goes, Until: null }).Sum(c => c.Tonight.Families - c.Tonight.Sent),
                classes.Sum(c => c.Tonight.Sent));
        }

        if (SendAlertRules.Check(day, evening, now, settings) is { } alert
            // Once the token's refusal has been said, what fails because of it isn't news.
            && raised.All(a => a.Kind != alert.Kind && a.Kind != SendAlertKind.TokenRefused)
            && await store.TryRaiseAsync(today, alert, now, cancellationToken))
        {
            logger.LogWarning(
                "Send alert {Kind} on {Date}: {Missed} of {Total} {Error}", alert.Kind, today, alert.Missed, alert.Total, alert.Error);
            raised = (await store.GetSinceAsync(today, cancellationToken)).Where(a => a.Date == today).ToList();
        }

        if (!settings.CanEmail)
        {
            return;
        }

        foreach (var waiting in raised.Where(a => a.EmailedAt is null && a.EmailTries < MaxEmailTries))
        {
            if (!await store.TryClaimEmailAsync(waiting.Date, waiting.Kind, waiting.EmailTries, cancellationToken))
            {
                continue;
            }

            var (subject, body) = SendAlertRules.Email(
                waiting.Kind, waiting.Date, waiting.Missed, waiting.Total, waiting.Error, settings.Server);
            if (await sender.SendAsync(subject, body, cancellationToken))
            {
                await store.MarkEmailedAsync(waiting.Date, waiting.Kind, clock.GetUtcNow(), cancellationToken);
            }
        }
    }
}
