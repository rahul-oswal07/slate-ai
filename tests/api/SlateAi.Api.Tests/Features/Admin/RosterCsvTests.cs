using SlateAi.Api.Features.Admin;

namespace SlateAi.Api.Tests.Features.Admin;

/// <summary>The class list CSV of the admin children page (T-152).</summary>
public sealed class RosterCsvTests
{
    private static readonly HashSet<int> Taken = [4];

    [Fact]
    public void Reads_rows_after_a_header_with_codes_or_language_names_and_optional_numbers()
    {
        var rows = RosterCsv.Parse(
            "\uFEFFRoll,Name,Language,Number 1,Number 2\r\n1,Ananya,kn,98765 43210,\r\n2, Ravi ,Telugu,,+91 98450 12345\r\n\r\n3,Meena,ಕನ್ನಡ", Taken);

        Assert.All(rows, r => Assert.Empty(r.Problems));
        Assert.Equal([(2, 1, "Ananya", "kn"), (3, 2, "Ravi", "te"), (5, 3, "Meena", "kn")],
            rows.Select(r => (r.Line, r.RollNo!.Value, r.Name, r.Language!)));
        Assert.Equal(("+919876543210", null), (rows[0].Phone, rows[0].Phone2));
        Assert.Equal((null, "+919845012345"), (rows[1].Phone, rows[1].Phone2));
    }

    [Theory]
    [InlineData("1;Ananya;kn")]
    [InlineData("1\tAnanya\tkn")]
    [InlineData("\"1\",\"Ananya\",\"kn\"")]
    public void Reads_semicolons_tabs_and_quotes_and_needs_no_header(string csv)
    {
        var row = Assert.Single(RosterCsv.Parse(csv, Taken));

        Assert.Equal((1, "Ananya", "kn"), (row.RollNo, row.Name, row.Language));
    }

    [Fact]
    public void A_quoted_field_keeps_its_comma_quotes_and_line_break_and_later_rows_keep_their_line()
    {
        var rows = RosterCsv.Parse("1,\"A, \"\"B\"\"\nC\",kn\n2,Ravi,te", Taken);

        Assert.Equal("A, \"B\"\nC", rows[0].Name);
        Assert.Equal(3, rows[1].Line);
    }

    [Theory]
    [InlineData("x1,Ananya,kn", RosterProblem.RollNo)]
    [InlineData("0,Ananya,kn", RosterProblem.RollNo)]
    [InlineData("1000,Ananya,kn", RosterProblem.RollNo)]
    [InlineData("4,Ananya,kn", RosterProblem.RollTaken)]
    [InlineData("1,,kn", RosterProblem.Name)]
    [InlineData("1,Ananya,French", RosterProblem.Language)]
    [InlineData("1,Ananya", RosterProblem.Language)]
    [InlineData("1,Ananya,kn,12345", RosterProblem.Phone)]
    [InlineData("1,Ananya,kn,,12345", RosterProblem.Phone2)]
    public void Each_bad_value_is_named(string csv, string problem) =>
        Assert.Equal([problem], Assert.Single(RosterCsv.Parse(csv, Taken)).Problems);

    [Fact]
    public void The_second_row_with_a_roll_number_is_the_one_with_the_problem()
    {
        var rows = RosterCsv.Parse("1,Ananya,kn\n1,Ravi,te", Taken);

        Assert.Empty(rows[0].Problems);
        Assert.Equal([RosterProblem.RollTwice], rows[1].Problems);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n")]
    [InlineData("Roll,Name,Language")]
    public void A_file_without_children_has_no_rows(string csv) => Assert.Empty(RosterCsv.Parse(csv, Taken));
}
