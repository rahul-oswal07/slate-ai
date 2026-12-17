using System.Globalization;
using System.Text.RegularExpressions;
using SlateAi.Api.Curriculum;

namespace SlateAi.Api.Features.CatchUps.Practice;

/// <summary>
/// "Choose another question" on a catch-up (T-168): code makes the next picture question from the same lesson's practice
/// rule and works out its answer (guardrail 4). No AI. Pure: the same <see cref="Random"/> seed gives the same question.
/// </summary>
public static partial class AnotherQuestion
{
    private const int Tries = 200;

    /// <summary>
    /// A question of the same kind with other numbers, or null when there is none to offer. Never the one she has, nor the
    /// activity's, nor one whose answer is already written in <paramref name="texts"/> (what the family hears and reads).
    /// </summary>
    public static CheckData? Next(
        CheckData current, ActivityData activity, IEnumerable<string?> texts, PracticeRule rule, Random rng)
    {
        var written = texts.OfType<string>().SelectMany(t => Number().Matches(t)).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < Tries; i++)
        {
            var next = ProblemGenerator.Make(rule, rng);
            if (next.Kind != current.Kind
                || next.Question == current.Question
                || next.Question == activity.Question
                || written.Contains(next.Answer.ToString(CultureInfo.InvariantCulture)))
            {
                continue;
            }

            if (Sentence(current, next) is (true, var prompt))
            {
                return new CheckData(
                    current.CompetencyId, next.Kind, next.Question, next.Options, next.CorrectIndex, next.Answer, prompt);
            }
        }

        return null;
    }

    /// <summary>
    /// A3's sentence for the new numbers. A sum or a single number is shown without it (T-187), so it goes. Place value and
    /// biggest/smallest need it: each old number in it becomes the new one, and if it has any other number, or the place
    /// asked for would change, this question doesn't fit.
    /// </summary>
    private static (bool Fits, string? Prompt) Sentence(CheckData current, Problem next)
    {
        if (current.Prompt is null || next.Kind is not ("placeValue" or "biggest" or "smallest"))
        {
            return (true, null);
        }

        var before = Number().Matches(current.Question).Select(m => m.Value).ToList();
        var after = Number().Matches(next.Question).Select(m => m.Value).ToList();
        if (before.Count != after.Count || before.Distinct().Count() != before.Count
            || (next.Kind == "placeValue" && Place(current.Answer) != Place(next.Answer)))
        {
            return (false, null);
        }

        var swap = before.Zip(after).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal);
        return Number().Matches(current.Prompt).All(m => swap.ContainsKey(m.Value))
            ? (true, Number().Replace(current.Prompt, m => swap[m.Value]))
            : (false, null);
    }

    /// <summary>40 → 10, 300 → 100: the place a place-value question asks about.</summary>
    private static int Place(int answer) => answer >= 100 ? 100 : answer >= 10 ? 10 : 1;

    [GeneratedRegex(@"\d+")]
    private static partial Regex Number();
}
