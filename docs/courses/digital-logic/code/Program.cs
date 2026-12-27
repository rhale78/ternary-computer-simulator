namespace LogicCourse;

/// <summary>Starts one example of the course. Run it with: dotnet run --project docs/courses/digital-logic/code -- name</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        string name = args.Length > 0 ? args[0] : "";
        string[] rest = args.Skip(1).ToArray();
        switch (name)
        {
            case "tables":
                return TablesLab.Run(rest);
            case "adders":
                return AddersLab.Run();
            case "synth":
                return SynthLab.Run();
            case "registers":
                return RegistersLab.Run();
            case "traffic":
                return TrafficLab.Run();
            case "timing":
                return TimingLab.Run();
            case "fanout":
                return FanOutLab.Run(rest);
            case "verilog":
                return VerilogLab.Run(rest);
            default:
                Console.WriteLine("Usage: dotnet run --project docs/courses/digital-logic/code -- <name>");
                Console.WriteLine("  tables [GATE ...]   truth tables of gates of the library (week 3, 4)");
                Console.WriteLine("  adders              half and full adders, ternary and binary, checked on every input (week 7, 9)");
                Console.WriteLine("  synth               a truth table with don't-cares turned into gates (week 5)");
                Console.WriteLine("  registers           a register, a shift register and a counter, run cycle by cycle (week 10, 11)");
                Console.WriteLine("  traffic             a state machine with three states in one trit (week 12)");
                Console.WriteLine("  timing              ripple adder against carry-select adder (week 13)");
                Console.WriteLine("  fanout [n buffers]  one flip-flop driving many gates, with and without buffers (week 13)");
                Console.WriteLine("  verilog [folder] [traffic]   writes the full adder (or the traffic light) as Verilog (week 14)");
                return 2;
        }
    }
}
