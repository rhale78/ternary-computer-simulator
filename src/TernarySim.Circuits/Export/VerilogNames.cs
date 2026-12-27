using System.Text;

namespace TernarySim.Circuits.Export;

/// <summary>Turns the names of a design into Verilog identifiers. One object keeps the names of one module apart.</summary>
public sealed class VerilogNames
{
    // Verilog-2001 and SystemVerilog, because many tools read .v files as the latter.
    private static readonly HashSet<string> Keywords = new HashSet<string>(
        """
        always and assign automatic begin buf bufif0 bufif1 case casex casez cell cmos config deassign default defparam design disable edge
        else end endcase endconfig endfunction endgenerate endmodule endprimitive endspecify endtable endtask event for force forever fork
        function generate genvar highz0 highz1 if ifnone incdir include initial inout input instance integer join large liblist library
        localparam macromodule medium module nand negedge nmos nor noshowcancelled not notif0 notif1 or output parameter pmos posedge
        primitive pull0 pull1 pulldown pullup pulsestyle_onevent pulsestyle_ondetect rcmos real realtime reg release repeat rnmos rpmos
        rtran rtranif0 rtranif1 scalared showcancelled signed small specify specparam strong0 strong1 supply0 supply1 table task time tran
        tranif0 tranif1 tri tri0 tri1 triand trior trireg unsigned use vectored wait wand weak0 weak1 while wire wor xnor xor
        alias assert assume before bind bins binsof bit break byte chandle checker class clocking const constraint context continue cover
        covergroup coverpoint cross dist do enum expect export extends extern final first_match foreach global iff ignore_bins illegal_bins
        implements implies import inside int interface intersect join_any join_none let local logic longint matches modport new nexttime null
        package packed priority program property protected pure rand randc randcase randsequence ref restrict return sequence shortint
        shortreal soft solve static string strong struct super sync_accept_on tagged this throughout timeprecision timeunit type typedef
        union unique unique0 until untyped var virtual void wait_order weak wildcard with within
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private readonly HashSet<string> _taken = new HashSet<string>();

    /// <summary>Everything that is not a letter, a digit or _ becomes _. A leading digit gets _ in front, a keyword _ behind.</summary>
    public static string Legal(string name)
    {
        StringBuilder text = new StringBuilder(name.Length + 1);
        foreach (char c in name)
        {
            text.Append(char.IsAsciiLetterOrDigit(c) ? c : '_');
        }
        if (text.Length == 0 || char.IsAsciiDigit(text[0]))
        {
            text.Insert(0, '_');
        }
        string legal = text.ToString();
        return Keywords.Contains(legal) ? legal + "_" : legal;
    }

    /// <summary>
    /// Reserves a name in this module. If it is taken, the suffix is added, and a number from 2 on if that is not enough.
    /// </summary>
    public string Claim(string name, string suffix = "")
    {
        string legal = Legal(name);
        if (_taken.Add(legal))
        {
            return legal;
        }
        if (suffix.Length > 0 && _taken.Add(legal + suffix))
        {
            return legal + suffix;
        }
        string stem = legal + (suffix.Length > 0 ? suffix : "_");
        for (int i = 2; ; i++)
        {
            if (_taken.Add(stem + i))
            {
                return stem + i;
            }
        }
    }
}
