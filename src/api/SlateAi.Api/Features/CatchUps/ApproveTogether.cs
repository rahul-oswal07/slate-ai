using SlateAi.Api.Data.Entities;

namespace SlateAi.Api.Features.CatchUps;

/// <summary>One catch-up she ticked, at the version she ticked (T-166).</summary>
public sealed record TickedPackage(Guid PackageId, int ScriptVersion);

/// <summary>What happened to one ticked catch-up: see <see cref="ApproveTogether"/>.</summary>
public sealed record TickedResult(Guid PackageId, string Result);

/// <summary>
/// "Approve the N you checked" (T-166, D-28, D-57): each catch-up is judged on its own by the same rule as one approval,
/// ready and at the version she ticked (guardrail 3). One that doesn't fit is refused and named, never skipped silently.
/// Pure, so the store and the tests' fake decide the same way.
/// </summary>
public static class ApproveTogether
{
    public const string Approved = "approved";

    /// <summary>It has a newer version than the one she ticked, or she withdrew it meanwhile: she checks it again.</summary>
    public const string Changed = "changed";

    /// <summary>At that version but not ready: needs review, being written or failed.</summary>
    public const string NotReady = "notReady";

    /// <summary>Not a catch-up of this class.</summary>
    public const string NotFound = "notFound";

    /// <summary>More than a class ever has in a week.</summary>
    public const int Max = 100;

    /// <summary>Whether this one may be approved now.</summary>
    public static bool Fits(CatchUpPackage package, Guid classId, int scriptVersion) =>
        package.ClassId == classId && package.Status == PackageStatus.Ready && package.ScriptVersion == scriptVersion;

    /// <summary>What to tell her, from how the catch-up stands after the request. The same on a replay.</summary>
    public static string Result(CatchUpPackage? package, Guid classId, int scriptVersion) =>
        package is null || package.ClassId != classId ? NotFound
        : package.Status is PackageStatus.Approved or PackageStatus.Sent && package.ApprovedScriptVersion == scriptVersion ? Approved
        : package.ScriptVersion != scriptVersion || package.Status == PackageStatus.Ready ? Changed
        : NotReady;
}
