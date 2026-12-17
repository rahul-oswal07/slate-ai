namespace SlateAi.Api.Features.Parent;

/// <summary>What a family can tap under "We need help" (T-181): fixed choices only, so nothing needs reading for safety.</summary>
public static class HelpChoice
{
    public const string CouldntDo = "couldntDo";
    public const string AudioUnclear = "audioUnclear";
    public const string CallMe = "callMe";

    public static readonly string[] All = [CouldntDo, AudioUnclear, CallMe];
}
