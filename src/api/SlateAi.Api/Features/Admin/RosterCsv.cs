using System.Text;

namespace SlateAi.Api.Features.Admin;

/// <summary>What is wrong with a child's field, as a code the page words (T-152).</summary>
public static class RosterProblem
{
    public const string RollNo = "rollNo";

    /// <summary>A child already in the class has the roll number.</summary>
    public const string RollTaken = "rollTaken";

    /// <summary>An earlier row of the same file has the roll number.</summary>
    public const string RollTwice = "rollTwice";
    public const string Name = "name";
    public const string Language = "language";
    public const string Phone = "phone";
    public const string Phone2 = "phone2";
}

/// <summary>One child typed on the page or read from a row, as it would be stored; a field with a problem stays null.</summary>
/// <param name="Line">The row's line in the file, from 1; 0 for a child typed on the page.</param>
public sealed record RosterRow(
    int Line, int? RollNo, string Name, string? Language, string? Phone, string? Phone2, IReadOnlyList<string> Problems);

/// <summary>
/// The class list on the admin children page (T-152): the rules for one child, and reading a CSV of them (roll number,
/// name, home language, Number 1, Number 2). Pure, so it is unit-tested on its own. No AI: names stay here (guardrail 1).
/// </summary>
public static class RosterCsv
{
    public const int MaxRollNo = 999;
    public const int MaxName = 50;

    /// <summary>More than any class; a longer file is the wrong one.</summary>
    public const int MaxRows = 200;

    private static readonly Dictionary<string, string> LanguageNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["kannada"] = "kn", ["english"] = "en", ["telugu"] = "te", ["tamil"] = "ta", ["hindi"] = "hi",
        ["ಕನ್ನಡ"] = "kn", ["తెలుగు"] = "te", ["தமிழ்"] = "ta", ["हिन्दी"] = "hi", ["हिंदी"] = "hi",
    };

    /// <param name="takenRollNos">Roll numbers already in the class.</param>
    public static RosterRow Check(
        int line, string? rollNo, string? name, string? language, string? phone, string? phone2, IReadOnlySet<int> takenRollNos)
    {
        var problems = new List<string>();
        int? roll = int.TryParse(rollNo?.Trim(), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= MaxRollNo ? number : null;
        if (roll is null)
        {
            problems.Add(RosterProblem.RollNo);
        }
        else if (takenRollNos.Contains(roll.Value))
        {
            problems.Add(RosterProblem.RollTaken);
        }

        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length is < 1 or > MaxName)
        {
            problems.Add(RosterProblem.Name);
        }

        var typed = language?.Trim() ?? "";
        var (code, languageError) = HomeLanguageRules.Normalise(LanguageNames.GetValueOrDefault(typed, typed));
        if (languageError is not null)
        {
            problems.Add(RosterProblem.Language);
        }

        var (one, oneError) = ParentPhoneRules.Normalise(phone);
        if (oneError is not null)
        {
            problems.Add(RosterProblem.Phone);
        }

        var (two, twoError) = ParentPhoneRules.Normalise(phone2);
        if (twoError is not null)
        {
            problems.Add(RosterProblem.Phone2);
        }

        return new RosterRow(line, roll, trimmed, code, one, two, problems);
    }

    /// <summary>
    /// Every row of the file with its problems. A first row whose roll number isn't a number is the header. Commas,
    /// semicolons or tabs, whichever the first line uses, and quoted fields as Excel writes them.
    /// </summary>
    public static IReadOnlyList<RosterRow> Parse(string csv, IReadOnlySet<int> takenRollNos)
    {
        var records = Records(csv.TrimStart('\uFEFF'));
        var rows = new List<RosterRow>();
        var seen = new HashSet<int>();
        foreach (var (line, fields) in records)
        {
            if (fields.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (rows.Count == 0 && line == records[0].Line && !fields[0].Any(char.IsAsciiDigit))
            {
                continue; // the header
            }

            string? Field(int index) => index < fields.Count ? fields[index] : null;
            var row = Check(line, Field(0), Field(1), Field(2), Field(3), Field(4), takenRollNos);
            if (row.RollNo is { } roll && !seen.Add(roll))
            {
                row = row with { Problems = [RosterProblem.RollTwice, .. row.Problems] };
            }

            rows.Add(row);
        }

        return rows;
    }

    private static List<(int Line, List<string> Fields)> Records(string csv)
    {
        var firstLine = csv.Split('\n', 2)[0];
        var separator = new[] { ',', ';', '\t' }.MaxBy(s => firstLine.Count(c => c == s));
        var records = new List<(int, List<string>)>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var line = 1;
        var start = 1;
        for (var i = 0; i < csv.Length; i++)
        {
            var c = csv[i];
            if (c == '\n')
            {
                line++;
            }

            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                }
                else if (i + 1 < csv.Length && csv[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && string.IsNullOrWhiteSpace(field.ToString()))
            {
                field.Clear();
                quoted = true;
            }
            else if (c == separator)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\n')
            {
                fields.Add(field.ToString());
                field.Clear();
                records.Add((start, fields));
                fields = [];
                start = line;
            }
            else if (c != '\r')
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            records.Add((start, fields));
        }

        return records;
    }
}
