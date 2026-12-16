using SlateAi.Api.Features.Attendance;

namespace SlateAi.Api.Features.Jobs;

/// <summary>When the team is told about an evening's sends, and where (T-201, D-137). <c>Alerts</c> section.</summary>
public sealed class AlertOptions
{
    public const string Section = "Alerts";

    /// <summary>Who gets the email. Empty (default): alerts show on /admin/jobs only.</summary>
    public List<string> To { get; set; } = [];

    /// <summary>The address it comes from.</summary>
    public string From { get; set; } = "";

    /// <summary>Which server this is, for the email's subject, e.g. "staging".</summary>
    public string Server { get; set; } = "";

    /// <summary>More than this share of the evening's messages failed, 0 to 1.</summary>
    public double MaxFailedShare { get; set; } = 0.2;

    /// <summary>And at least this many: one family's wrong number is not an outage.</summary>
    public int MinFailed { get; set; } = 3;

    /// <summary>If nothing has gone by this time (IST) though something should have.</summary>
    public TimeOnly NothingSentBy { get; set; } = new(18, 30);

    public SmtpOptions Smtp { get; set; } = new();

    public bool CanEmail => To.Count > 0 && !string.IsNullOrWhiteSpace(From) && !string.IsNullOrWhiteSpace(Smtp.Host);
}

public sealed class SmtpOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string User { get; set; } = "";

    /// <summary>Secret: only from user-secrets or App Service settings.</summary>
    public string Password { get; set; } = "";
}

public static class SendAlertKind
{
    /// <summary>Meta refused our access token: nothing can go until it is replaced.</summary>
    public const string TokenRefused = "tokenRefused";

    /// <summary>Too many of the evening's messages failed.</summary>
    public const string ManyFailed = "manyFailed";

    /// <summary>Something should have gone by now, and nothing has.</summary>
    public const string NothingSent = "nothingSent";
}

/// <summary>What became of the messages queued for phones on one day (IST).</summary>
/// <param name="Waiting">Tried, not gone yet.</param>
/// <param name="TokenRefused">How many Meta refused for our access token.</param>
/// <param name="FirstError">The code of the first one that failed or is being tried again.</param>
public sealed record DaySends(int Sent, int Waiting, int Failed, int TokenRefused, string? FirstError);

/// <param name="Overdue">Families whose evening message should have gone on the run just made.</param>
/// <param name="Sent">Families it has gone to.</param>
public sealed record EveningSends(int Overdue, int Sent);

/// <param name="Kind">A <see cref="SendAlertKind"/>.</param>
public sealed record RaisedAlert(string Kind, int Missed, int Total, string? Error);

/// <summary>Whether an evening's sends need an alert (T-201). Pure.</summary>
public static class SendAlertRules
{
    /// <summary>The codes a refused access token comes back with.</summary>
    public static readonly string[] TokenCodes = ["graph-190", "http-401"];

    /// <summary>
    /// The alert to raise now, or null. One cause gives one alert: with the token refused nothing else is said, and an
    /// evening that failed is not also one where nothing went.
    /// </summary>
    public static RaisedAlert? Check(DaySends day, EveningSends evening, DateTimeOffset now, AlertOptions options)
    {
        var tried = day.Sent + day.Waiting + day.Failed;
        if (day.TokenRefused > 0)
        {
            return new RaisedAlert(SendAlertKind.TokenRefused, day.Waiting + day.Failed, tried, TokenCodes[0]);
        }

        var settled = day.Sent + day.Failed;
        if (day.Failed >= options.MinFailed && day.Failed > options.MaxFailedShare * settled)
        {
            return new RaisedAlert(SendAlertKind.ManyFailed, day.Failed, settled, day.FirstError);
        }

        if (day.Sent > 0 || now < SchoolClock.At(SchoolClock.DateOf(now), options.NothingSentBy))
        {
            return null;
        }

        // To phones, or before that: the evening messages themselves were never made.
        return tried > 0 ? new RaisedAlert(SendAlertKind.NothingSent, tried, tried, day.FirstError)
            : evening is { Sent: 0, Overdue: > 0 } ? new RaisedAlert(SendAlertKind.NothingSent, evening.Overdue, evening.Overdue, null)
            : null;
    }

    /// <summary>The email: counts, a code and what to do. It is for the team, so it is in English only (D-137).</summary>
    public static (string Subject, string Body) Email(string kind, DateOnly date, int missed, int total, string? error, string server)
    {
        var what = kind switch
        {
            SendAlertKind.TokenRefused => "WhatsApp refused our access token",
            SendAlertKind.ManyFailed => $"{missed} of {total} messages to families failed",
            _ => "no messages to families have gone this evening",
        };
        var act = kind switch
        {
            SendAlertKind.TokenRefused =>
                $"Messages not sent: {missed}. None can go until WhatsApp__AccessToken is replaced on the server. Then press Retry on each failed one in Admin > Delivery log.",
            SendAlertKind.ManyFailed => "Admin > Delivery log says why each one failed, and can send it again.",
            _ => $"Waiting: {missed}. Admin > Jobs shows what holds them. Admin > Delivery log shows what was tried.",
        };
        var on = date.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var where = string.IsNullOrWhiteSpace(server) ? "Tappida Paatha" : $"Tappida Paatha ({server})";
        return (
            $"{where}: {what}",
            $"{where}, {on}: {what}.\n\n{(error is null ? "" : $"First error: {error}\n")}{act}\n\n" +
            "You get at most one email of each kind per evening.\n");
    }
}
