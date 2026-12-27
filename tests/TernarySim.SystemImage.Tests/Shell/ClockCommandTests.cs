using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>DATE and TIME set the clock of the whole system until the next start: for the shell, programs and the dates of files.</summary>
public sealed class ClockCommandTests
{
    [Fact]
    public void Date_and_time_are_set_for_everybody_and_can_go_back()
    {
        ShellSystem shell = ShellSystem.Boot();
        string before = shell.Run("date");
        Assert.Contains("Today is Tue 2028-02-29", shell.Run("date 2-29-2028"), StringComparison.Ordinal);
        Assert.Contains("The time is 23:59:5", shell.Run("time 23:59:59"), StringComparison.Ordinal);
        Thread.Sleep(1_100);                                                 // the chip follows the time of the host
        Assert.Contains("Today is Wed 2028-03-01", shell.Run("date"), StringComparison.Ordinal);
        shell.Run("time 7:30");
        shell.Run("echo x > c:\\new.txt");
        Assert.Contains("2028-03-01  07:30", shell.Run("dir c:\\new.txt"), StringComparison.Ordinal);
        Assert.Contains("Today is", shell.Run("date /host"), StringComparison.Ordinal);
        Assert.Equal(before, shell.Run("date"));
    }

    [Theory]
    [InlineData("date 2-29-2027")]
    [InlineData("date 1-1-1979")]
    [InlineData("date tomorrow")]
    [InlineData("time 24:00")]
    [InlineData("time 12:60")]
    [InlineData("time noon")]
    public void Nonsense_changes_nothing(string command)
    {
        ShellSystem shell = ShellSystem.Boot();
        string before = shell.Run("date");
        Assert.Contains("Write it like", shell.Run(command), StringComparison.Ordinal);
        Assert.Equal(before, shell.Run("date"));
    }
}
