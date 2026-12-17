using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Jobs;

namespace SlateAi.Api.Tests.Features.Jobs;

/// <summary>T-201: when the team is told that an evening's sends failed.</summary>
public sealed class SendAlertRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 17);
    private static readonly EveningSends Quiet = new(0, 0);
    private static readonly AlertOptions Options = new();

    [Theory]
    [InlineData(10, 2, false)] // under three: a wrong number or two
    [InlineData(12, 3, false)] // 3 of 15 is exactly a fifth, not more
    [InlineData(11, 3, true)]
    [InlineData(0, 3, true)]
    [InlineData(0, 2, false)]
    public void Many_failed_needs_both_the_share_and_the_number(int sent, int failed, bool alert)
    {
        var raised = SendAlertRules.Check(new DaySends(sent, 0, failed, 0, "http-502"), Quiet, At(18, 5), Options);

        Assert.Equal(alert ? new RaisedAlert(SendAlertKind.ManyFailed, failed, sent + failed, "http-502") : null, raised);
    }

    [Fact]
    public void One_refused_token_is_enough_at_any_time_and_is_said_instead_of_the_rest()
    {
        Assert.Equal(
            new RaisedAlert(SendAlertKind.TokenRefused, 5, 5, "graph-190"),
            SendAlertRules.Check(new DaySends(0, 1, 4, 4, "http-502"), Quiet, At(18, 45), Options));
        Assert.Equal(SendAlertKind.TokenRefused, SendAlertRules.Check(new DaySends(0, 0, 1, 1, "graph-190"), Quiet, At(9, 0), Options)?.Kind);
    }

    [Theory]
    [InlineData(18, 29, false)]
    [InlineData(18, 30, true)]
    [InlineData(23, 59, true)]
    public void Nothing_sent_is_said_from_half_past_six(int hour, int minute, bool alert)
    {
        Assert.Equal(
            alert ? new RaisedAlert(SendAlertKind.NothingSent, 2, 2, "timeout") : null,
            SendAlertRules.Check(new DaySends(0, 2, 0, 0, "timeout"), Quiet, At(hour, minute), Options));
        Assert.Equal(
            alert ? new RaisedAlert(SendAlertKind.NothingSent, 4, 4, null) : null,
            SendAlertRules.Check(new DaySends(0, 0, 0, 0, null), new EveningSends(4, 0), At(hour, minute), Options));
    }

    [Fact]
    public void A_quiet_evening_one_that_went_and_one_still_being_tried_raise_nothing()
    {
        Assert.Null(SendAlertRules.Check(new DaySends(0, 0, 0, 0, null), Quiet, At(19, 0), Options)); // nobody absent
        Assert.Null(SendAlertRules.Check(new DaySends(1, 4, 0, 0, "timeout"), Quiet, At(19, 0), Options));
        Assert.Null(SendAlertRules.Check(new DaySends(0, 0, 0, 0, null), new EveningSends(1, 5), At(19, 0), Options)); // demo: no phones
    }

    [Theory]
    [InlineData(SendAlertKind.TokenRefused, "Tappida Paatha (staging): WhatsApp refused our access token")]
    [InlineData(SendAlertKind.ManyFailed, "Tappida Paatha (staging): 4 of 9 messages to families failed")]
    [InlineData(SendAlertKind.NothingSent, "Tappida Paatha (staging): no messages to families have gone this evening")]
    public void The_email_has_the_counts_the_first_error_and_what_to_do(string kind, string subject)
    {
        var email = SendAlertRules.Email(kind, Today, 4, 9, "graph-190", "staging");

        Assert.Equal(subject, email.Subject);
        Assert.Contains("17 December 2026", email.Body);
        Assert.Contains("First error: graph-190", email.Body);
        Assert.Contains("Delivery log", email.Body);
        Assert.DoesNotContain("First error", SendAlertRules.Email(kind, Today, 4, 9, null, "").Body);
    }

    private static DateTimeOffset At(int hour, int minute) => SchoolClock.At(Today, new TimeOnly(hour, minute));
}
