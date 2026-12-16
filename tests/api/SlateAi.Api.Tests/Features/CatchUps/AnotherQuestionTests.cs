using SlateAi.Api.Curriculum;
using SlateAi.Api.Features.CatchUps;
using SlateAi.Api.Features.CatchUps.Practice;
using SlateAi.Api.Features.CatchUps.Verify;

namespace SlateAi.Api.Tests.Features.CatchUps;

/// <summary>T-168: the next picture question is made and worked out by code, from the same lesson.</summary>
public sealed class AnotherQuestionTests
{
    private static readonly ActivityData Activity = new("M3", "sub", "43 − 18", [43, 18], 25, null, null);

    public static TheoryData<string> Kinds => new(PracticeRule.Kinds);

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_kind_gives_a_new_question_whose_answer_code_can_work_out_again(string kind)
    {
        var rule = new PracticeRule(kind, 3, Carry: "ones", Borrow: "tens");
        var first = ProblemGenerator.Make(rule, new Random(1));
        var current = new CheckData("M3", first.Kind, first.Question, first.Options, first.CorrectIndex, first.Answer, null);

        for (var seed = 0; seed < 50; seed++)
        {
            var next = AnotherQuestion.Next(current, Activity, [], rule, new Random(seed))!;

            Assert.Equal((kind, "M3"), (next.Kind, next.CompetencyId));
            Assert.NotEqual(current.Question, next.Question);
            Assert.Equal(CodeChecks.Recompute(next.Kind, next.Question), next.Answer);
            Assert.Equal(next.Answer, next.Options[next.CorrectIndex]);
            Assert.Equal(3, next.Options.Distinct().Count());
        }
    }

    [Fact]
    public void An_answer_already_in_what_the_family_hears_or_reads_is_never_asked()
    {
        var rule = new PracticeRule("sub", 2, Borrow: "tens");
        var current = new CheckData("M3", "sub", "52 − 27", [25, 35, 15], 0, 25, null);
        var script = string.Join(' ', Enumerable.Range(10, 50)); // says 10 to 59

        var answers = Enumerable.Range(0, 50)
            .Select(seed => AnotherQuestion.Next(current, Activity, [script], rule, new Random(seed)))
            .OfType<CheckData>().Select(c => c.Answer).ToList();

        Assert.NotEmpty(answers);
        Assert.All(answers, a => Assert.True(a > 59, $"{a} is in the script"));
    }

    [Fact]
    public void A_sentence_about_the_old_sum_goes_because_the_page_shows_only_the_sum()
    {
        var current = new CheckData("M3", "sub", "52 − 27", [25, 35, 15], 0, 25, "52 − 27 ఏ బొమ్మలో ఉంది?");

        Assert.Null(AnotherQuestion.Next(current, Activity, [], new PracticeRule("sub", 2, Borrow: "tens"), new Random(3))!.Prompt);
    }

    [Fact]
    public void A_biggest_number_question_keeps_its_sentence_with_the_new_numbers()
    {
        var current = new CheckData(
            "M3", "biggest", "246 · 642 · 624", [246, 642, 624], 1, 642, "246, 642, 624 లో అతి పెద్ద సంఖ్య ఏ బొమ్మలో ఉంది?");

        var next = AnotherQuestion.Next(current, Activity, [], new PracticeRule("biggest", 3), new Random(3))!;

        Assert.Equal($"{next.Options[0]}, {next.Options[1]}, {next.Options[2]} లో అతి పెద్ద సంఖ్య ఏ బొమ్మలో ఉంది?", next.Prompt);
        Assert.Equal(next.Options.Max(), next.Answer);
    }

    [Fact]
    public void A_place_value_question_stays_at_the_same_place()
    {
        var current = new CheckData("M3", "placeValue", "2 in 294", [2, 20, 200], 2, 200, "294 ರಲ್ಲಿ 2 ರ ಸ್ಥಾನಬೆಲೆ ಯಾವ ಚಿತ್ರ ತೋರಿಸುತ್ತದೆ?");

        for (var seed = 0; seed < 50; seed++)
        {
            var next = AnotherQuestion.Next(current, Activity, [], new PracticeRule("placeValue", 3), new Random(seed))!;
            var parts = next.Question.Split(" in ");

            Assert.True(next.Answer >= 100, next.Question);
            Assert.Equal($"{parts[1]} ರಲ್ಲಿ {parts[0]} ರ ಸ್ಥಾನಬೆಲೆ ಯಾವ ಚಿತ್ರ ತೋರಿಸುತ್ತದೆ?", next.Prompt);
        }
    }

    [Fact]
    public void A_sentence_with_a_number_code_does_not_know_offers_no_other_question()
    {
        var current = new CheckData("M3", "biggest", "246 · 642 · 624", [246, 642, 624], 1, 642, "3 సంఖ్యలలో పెద్దది ఏది?");

        Assert.Null(AnotherQuestion.Next(current, Activity, [], new PracticeRule("biggest", 3), new Random(3)));
    }
}
