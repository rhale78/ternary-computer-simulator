namespace TernarySim.Server.Debug;

/// <summary>Names of the ports in docs/spec/02-machine.md.</summary>
public static class PortNames
{
    private static readonly string[] Devices =
    [
        "pins", "interrupt controller", "timer", "keyboard", "mouse", "video", "disk", "host bridge", "clock", "sound", "serial port", "system", "network", "counters",
        "second interrupt controller", "binary coprocessor", "math chip", "bus watcher",
    ];

    private static readonly Dictionary<int, string> Names = new Dictionary<int, string>
    {
        [0] = "A PINS", [1] = "A DIRECTION", [2] = "A CHANGED", [3] = "A ENABLE", [-1] = "B PINS", [-2] = "B DIRECTION", [-3] = "B CHANGED", [-4] = "B ENABLE",
        [9] = "PENDING", [10] = "ENABLE", [11] = "CURRENT",
        [18] = "COUNT", [19] = "RELOAD", [20] = "CONTROL",
        [27] = "DATA", [28] = "STATUS", [29] = "MODS",
        [34] = "PY", [35] = "PX", [36] = "COL", [37] = "ROW", [38] = "BUTTONS", [39] = "WHEEL", [40] = "EVENTS",
        [42] = "BORDER", [43] = "PALDATA", [44] = "PALINDEX", [45] = "MODE", [46] = "START", [47] = "CURSOR", [48] = "SHAPE", [49] = "FRAME",
        [53] = "SIZE", [54] = "COMMAND", [55] = "SECTOR", [56] = "ADDRESS", [57] = "COUNT", [58] = "STATUS",
        [63] = "RUN", [64] = "REQUEST",
        [69] = "WEEKDAY", [70] = "YEAR", [71] = "MONTH", [72] = "MILLIS", [73] = "SECOND", [74] = "MINUTE", [75] = "HOUR", [76] = "DAY",
        [80] = "ENVELOPE", [81] = "VOICE", [82] = "FREQUENCY", [83] = "VOLUME", [84] = "WAVE", [85] = "SIDE",
        [90] = "DATA", [91] = "STATUS", [92] = "RATE", [93] = "CONTROL", [94] = "ERRORS",
        [97] = "SECRET", [98] = "EVENT", [99] = "DEBUG", [100] = "POST", [101] = "RANDOM", [102] = "POWER", [103] = "CLOCK",
        [106] = "CONTROL", [107] = "STATION", [108] = "COMMAND", [109] = "ADDRESS", [110] = "LENGTH", [111] = "STATUS", [112] = "ERRORS",
        [116] = "ENDED", [117] = "CHANNEL", [118] = "COUNT", [119] = "RELOAD", [120] = "COMPARE", [121] = "MODE",
        [126] = "PENDING", [127] = "ENABLE", [128] = "CURRENT",
        [131] = "BITS", [132] = "UPPER", [133] = "LOW", [134] = "BYTES", [135] = "ORDER", [136] = "NUMBER", [137] = "SECOND", [138] = "HALF", [139] = "SECOND HALF",
        [144] = "COMMAND", [145] = "A", [146] = "B", [147] = "RESULT", [148] = "MANTISSA",
        [149] = "CONTROL", [150] = "SELECT", [151] = "FROM", [152] = "TO", [153] = "KIND", [154] = "HIT", [155] = "ADDRESS", [156] = "COUNT",
        [-13] = "FOUND", [-12] = "DESTINATION STEP", [-11] = "SOURCE STEP", [-10] = "VALUE", [-9] = "CONTROL", [-8] = "SOURCE", [-7] = "DESTINATION", [-6] = "COUNT", [-5] = "ROWS",
    };

    /// <summary>For example "keyboard DATA".</summary>
    public static string Describe(int port)
    {
        if (port is >= -13 and < -4)
        {
            // The block mover is the only device below 0.
            return Names.TryGetValue(port, out string? register) ? $"block mover {register}" : "block mover";
        }
        // The chip with the pins has the ports around 0, but not port 4.
        int device = port < -4 ? -1 : (port + 4) / 9;
        if (device < 0 || device >= Devices.Length || Devices[device].Length == 0 || port == 4)
        {
            return "no device";
        }
        return Names.TryGetValue(port, out string? name) ? $"{Devices[device]} {name}" : Devices[device];
    }
}
