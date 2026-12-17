namespace SlateAi.Api.Features.Admin;

/// <summary>What a class needs on the admin classes page (T-150). Pure, so it is unit-tested on its own.</summary>
public static class ClassRules
{
    /// <summary>Karnataka's primary schools teach grades 1 to 7.</summary>
    public const int MinGrade = 1;
    public const int MaxGrade = 7;
    public const int MaxName = 20;

    /// <summary>The name as stored: trimmed, inner spaces single.</summary>
    public static string Name(string? input) =>
        string.Join(' ', (input ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>What is wrong with the class, by field; empty when it can be saved. <paramref name="grade"/> null: an edit, which keeps it.</summary>
    public static Dictionary<string, string[]> Check(
        Guid clientRequestId, string? name, int? grade, string? medium, IReadOnlyList<Guid>? teacherIds, Guid mainTeacherId)
    {
        var errors = new Dictionary<string, string[]>();
        if (clientRequestId == Guid.Empty)
        {
            errors["clientRequestId"] = ["Required."];
        }

        if (Name(name) is not { Length: >= 1 and <= MaxName })
        {
            errors["name"] = [$"Give the class a name of 1 to {MaxName} characters, e.g. 3A."];
        }

        if (grade is < MinGrade or > MaxGrade)
        {
            errors["grade"] = [$"Use a grade from {MinGrade} to {MaxGrade}."];
        }

        if (HomeLanguageRules.Normalise(medium).Error is { } mediumError)
        {
            errors["medium"] = [mediumError];
        }

        if (teacherIds is not { Count: > 0 })
        {
            errors["teacherIds"] = ["Choose at least one teacher."];
        }
        else if (!teacherIds.Contains(mainTeacherId))
        {
            errors["mainTeacherId"] = ["The main teacher must be one of the class's teachers."];
        }

        return errors;
    }
}
