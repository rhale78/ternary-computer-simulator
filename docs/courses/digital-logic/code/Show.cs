using System.Text;

namespace LogicCourse;

/// <summary>Small helpers to print trits the way the Lab draws them.</summary>
public static class Show
{
    /// <summary>One trit as -, 0 or +.</summary>
    public static string Sign(int trit)
    {
        return trit < 0 ? "-" : trit == 0 ? "0" : "+";
    }

    /// <summary>A number as balanced ternary digits 1, 0 and T, highest trit first, with the given number of trits.</summary>
    public static string Trits(int value, int width)
    {
        StringBuilder text = new StringBuilder();
        int rest = value;
        for (int i = 0; i < width; i++)
        {
            int digit = ((rest + 1) % 3 + 3) % 3 - 1;
            text.Insert(0, digit < 0 ? 'T' : digit == 0 ? '0' : '1');
            rest = (rest - digit) / 3;
        }
        return text.ToString();
    }
}
