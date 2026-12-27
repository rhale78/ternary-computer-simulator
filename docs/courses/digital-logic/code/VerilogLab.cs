using TernarySim.Circuits;
using TernarySim.Circuits.Export;
using TernarySim.Hardware.Datapath;

namespace LogicCourse;

/// <summary>Writes a module as Verilog files: the full adder of the board, or with the second argument "traffic" the traffic light of week 12.</summary>
public static class VerilogLab
{
    public static int Run(string[] args)
    {
        string folder = args.Length > 0 ? args[0] : "verilog-out";
        Directory.CreateDirectory(folder);
        bool traffic = args.Length > 1 && args[1] == "traffic";
        VerilogExport export = VerilogWriter.Write(traffic ? TrafficLab.BuildTernary() : Adders.FullAdder);
        foreach (VerilogFile file in export.Files)
        {
            File.WriteAllText(Path.Combine(folder, file.Name), file.Text);
            Console.WriteLine($"{file.Name}: {file.Text.Split('\n').Length} lines");
        }
        Console.WriteLine("Top module: " + export.Top);
        return 0;
    }
}
