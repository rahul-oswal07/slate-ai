using SlateAi.Api.Features.Admin;

namespace SlateAi.Api.Tests.Features.Admin;

/// <summary>What a class needs on the admin classes page (T-150).</summary>
public sealed class ClassRulesTests
{
    private static readonly Guid Request = Guid.NewGuid();
    private static readonly Guid Shobha = Guid.NewGuid();

    [Fact]
    public void A_complete_class_has_no_errors() =>
        Assert.Empty(ClassRules.Check(Request, "3A", 3, "kn", [Shobha], Shobha));

    [Fact]
    public void An_edit_needs_no_grade() =>
        Assert.Empty(ClassRules.Check(Request, "3A", null, "kn", [Shobha], Shobha));

    [Theory]
    [InlineData("  3   A ", "3 A")]
    [InlineData(null, "")]
    public void Names_are_trimmed(string? input, string expected) => Assert.Equal(expected, ClassRules.Name(input));

    [Theory]
    [InlineData("", 3, "kn", "name")]
    [InlineData("   ", 3, "kn", "name")]
    [InlineData("a name that is much too long", 3, "kn", "name")]
    [InlineData("3A", 0, "kn", "grade")]
    [InlineData("3A", 8, "kn", "grade")]
    [InlineData("3A", 3, "fr", "medium")]
    [InlineData("3A", 3, null, "medium")]
    public void Each_bad_value_names_its_field(string name, int grade, string? medium, string field) =>
        Assert.Equal([field], ClassRules.Check(Request, name, grade, medium, [Shobha], Shobha).Keys);

    [Fact]
    public void A_class_keeps_at_least_one_teacher_and_its_main_one_is_among_them()
    {
        Assert.Equal(["teacherIds"], ClassRules.Check(Request, "3A", 3, "kn", [], Shobha).Keys);
        Assert.Equal(["teacherIds"], ClassRules.Check(Request, "3A", 3, "kn", null, Shobha).Keys);
        Assert.Equal(["mainTeacherId"], ClassRules.Check(Request, "3A", 3, "kn", [Guid.NewGuid()], Shobha).Keys);
        Assert.Equal(["clientRequestId"], ClassRules.Check(Guid.Empty, "3A", 3, "kn", [Shobha], Shobha).Keys);
    }
}
