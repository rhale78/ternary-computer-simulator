namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>DATE$ = and TIME$ =: they set the clock of the whole system. More about it: Shell/ClockCommandTests.</summary>
public sealed class ClockTests
{
    [Fact]
    public void Date_and_time_can_be_set_in_the_ways_of_QBasic()
    {
        const string Program = """
            TIME$ = "13:45:00": DATE$ = "12-26-2026": PRINT DATE$; " "; LEFT$(TIME$, 7)
            DATE$ = "2/29/2028": PRINT DATE$
            DATE$ = "1-2-85": PRINT DATE$
            DATE$ = "03/04/31": PRINT DATE$
            DATE$ = "12-31-2099": PRINT DATE$
            DATE$ = "01-01-1980": PRINT DATE$
            DATE$ = "2027-07-09": PRINT DATE$
            d$ = DATE$: DATE$ = d$: PRINT DATE$
            TIME$ = "7": PRINT LEFT$(TIME$, 7)
            TIME$ = "8:5": PRINT LEFT$(TIME$, 7)
            DATE$ = "12-31-2026": TIME$ = "23:59:59": DO: LOOP WHILE LEFT$(TIME$, 2) = "23": PRINT DATE$; " "; LEFT$(TIME$, 7)
            TIME$ = "00:00:00": PRINT DATE$
            """;
        Dictionary<string, string> output = BasicSystem.RunAll([("C", Program)]);
        Assert.Equal("""
            2026-12-26 13:45:0
            2028-02-29
            1985-01-02
            2031-03-04
            2099-12-31
            1980-01-01
            2027-07-09
            2027-07-09
            07:00:0
            08:05:0
            2027-01-01 00:00:0
            2027-01-01
            exit 0
            """.Replace("\r\n", "\n"), output["C"].TrimEnd());
    }

    [Fact]
    public void Nonsense_is_an_illegal_function_call_and_changes_nothing()
    {
        string[] wrong =
        [
            "DATE$ = \"\"", "DATE$ = \"13-01-2026\"", "DATE$ = \"02-29-2027\"", "DATE$ = \"12-26\"", "DATE$ = \"12-26-1979\"",
            "DATE$ = \"12-26-2100\"", "DATE$ = \"12-26-202\"", "DATE$ = \"0-1-2026\"", "DATE$ = \"tomorrow\"", "DATE$ = \"1-1-2026x\"",
            "TIME$ = \"\"", "TIME$ = \"24:00:00\"", "TIME$ = \"12:60\"", "TIME$ = \"12:30:60\"", "TIME$ = \"12:\"", "TIME$ = \"-1:00\"",
            "TIME$ = \"1:2:3:4\"", "TIME$ = \"noon\"", "TIME$ = \"100\"",
        ];
        string program = "ON ERROR GOTO bad\nDATE$ = \"5-6-2030\": TIME$ = \"10:20\"\n" + string.Join('\n', wrong)
            + "\nPRINT n; DATE$; \" \"; LEFT$(TIME$, 5)\nEND\nbad: IF ERR = 5 THEN n = n + 1\nRESUME NEXT\n";
        Dictionary<string, string> output = BasicSystem.RunAll([("W", program), ("ONE", "DATE$ = \"99-99-9999\"\n")]);
        Assert.Equal($" {wrong.Length} 2030-05-06 10:20\nexit 0", output["W"].TrimEnd());
        Assert.StartsWith("Line 1: Illegal function call", output["ONE"], StringComparison.Ordinal);
    }
}
