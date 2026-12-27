using TernarySim.Core;

namespace TernarySim.Storage;

/// <summary>One 27-tryte directory entry. Attributes are one trit each: directory 1, read-only 3, hidden 9, system 27.</summary>
public sealed record TfsEntry(string Name, int Attributes, int Start, int Size, DateTime Stamp)
{
    public const int DirectoryAttribute = 1;
    public const int ReadOnlyAttribute = 3;
    public const int HiddenAttribute = 9;
    public const int SystemAttribute = 27;
    public const int Length = 27;
    public const int NameLength = 16;

    public bool IsDirectory => T3.GetTrit(Attributes, 0) == 1;

    public bool IsReadOnly => T3.GetTrit(Attributes, 1) == 1;

    /// <summary>Letters are the ASCII ones, so that matching without case is the same everywhere.</summary>
    public static bool IsNameCharacter(int c)
    {
        return c is > ' ' and < 127 && (char.IsAsciiLetterOrDigit((char)c) || "_-.~!#$%&()@^{}".Contains((char)c));
    }

    public static bool IsValidName(string name)
    {
        return name.Length is > 0 and <= NameLength && name is not ("." or "..") && name.All(c => IsNameCharacter(c));
    }

    /// <summary>The screen and the keyboard, the place where everything vanishes, and the serial line. The machine has them from DEVICE_NAMES in os/lib/sys.h, and a test compares both.</summary>
    public static IReadOnlyList<string> DeviceNames { get; } = ["CON", "NUL", "COM1"];

    public static bool IsDeviceName(string name)
    {
        return DeviceNames.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    public void Write(Span<short> target)
    {
        target[..Length].Clear();
        for (int i = 0; i < Math.Min(Name.Length, NameLength); i++)
        {
            target[i] = Name[i] <= T3.TryteMax ? (short)Name[i] : (short)'?';
        }
        target[16] = (short)Attributes;
        PutWord(target, 17, Start);
        PutWord(target, 19, Size);
        if (Stamp.Year > 1)
        {
            PutWord(target, 21, (Stamp.Year * 10000) + (Stamp.Month * 100) + Stamp.Day);
            PutWord(target, 23, (Stamp.Hour * 10000) + (Stamp.Minute * 100) + Stamp.Second);
        }
    }

    public static TfsEntry Read(ReadOnlySpan<short> source)
    {
        int length = source[..NameLength].IndexOf((short)0);
        string name = TryteText.Decode(source[..(length < 0 ? NameLength : length)]);
        return new TfsEntry(name, source[16], GetWord(source, 17), GetWord(source, 19), ReadStamp(GetWord(source, 21), GetWord(source, 23)));
    }

    internal static int GetWord(ReadOnlySpan<short> source, int offset)
    {
        return T3.Join(source[offset], source[offset + 1]);
    }

    internal static void PutWord(Span<short> target, int offset, int value)
    {
        target[offset] = (short)T3.Lo(value);
        target[offset + 1] = (short)T3.Hi(value);
    }

    private static DateTime ReadStamp(int date, int time)
    {
        int year = date / 10000;
        int month = date / 100 % 100;
        int day = date % 100;
        if (year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return default;
        }
        DateTime stamp = new(year, month, day);
        bool goodTime = time >= 0 && time / 10000 < 24 && time / 100 % 100 < 60 && time % 100 < 60;
        return goodTime ? stamp.AddHours(time / 10000).AddMinutes(time / 100 % 100).AddSeconds(time % 100) : stamp;
    }
}
