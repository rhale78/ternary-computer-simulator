using TernarySim.Circuits;
using TernarySim.Circuits.Export;

namespace TernarySim.Hardware.Export;

/// <summary>Verilog written by hand: the memory arrays, which the design describes by behaviour as well, and the test bench.</summary>
internal static class VerilogMemories
{
    /// <summary>Verilog for the arrays the processor needs. Video, disk and the other devices of the board have none.</summary>
    public static VerilogMacro? BodyOf(MacroDef macro)
    {
        return macro.Name switch
        {
            "CacheSram" => new VerilogMacro(CacheSram(6), true),
            "CacheSramSmall" => new VerilogMacro(CacheSram(5), true),
            "CacheTagCopy" => new VerilogMacro(CacheTagCopy(6), true),
            "CacheTagCopySmall" => new VerilogMacro(CacheTagCopy(5), true),
            "GuardSram" => new VerilogMacro(GuardSram, true),
            "RamBank" => new VerilogMacro(RamBank(12), true),
            "UpperRamBank" => new VerilogMacro(RamBank(13), true),
            "Rom" => new VerilogMacro(Rom),
            _ => null,
        };
    }

    /// <summary>
    /// Asynchronous read, because the pipeline wants the answer in the cycle in which it gives the index. That fits distributed RAM, not block RAM.
    /// The marks "in use" are flip-flops, because CLEAR resets all of them at once.
    /// </summary>
    /// <param name="trits">How many trits choose the row.</param>
    private static string CacheSram(int trits)
    {
        int entries = Core.T3.Pow3(trits);
        int bits = trits == 5 ? 8 : 10;
        return $$"""
            // Behaviour, not gates. The read is asynchronous: DATA and TAG follow INDEX within the cycle. FPGA tools can
            // map that to distributed RAM (small tables), not to block RAM, which answers one clock edge later.
            reg [17:0] cells [0:{{entries - 1}}];
            reg [15:0] tags [0:{{entries - 1}}];
            reg [{{entries - 1}}:0] in_use; // a tag's top trit is + or 0, so one bit is enough
            wire [{{bits - 1}}:0] entry = position(INDEX);
            wire [{{bits - 1}}:0] other = position(LOOK); // where an entry leaves
            integer i;

            // Trits to a row number: -{{entries / 2}}..{{entries / 2}} becomes 0..{{entries - 1}}.
            function [{{bits - 1}}:0] position;
                input [{{(2 * trits) - 1}}:0] trits;
                integer k;
                begin
                    position = {{bits}}'d0;
                    for (k = {{trits - 1}}; k >= 0; k = k - 1) // times 3 as a sum: no multiplier needed
                        position = position + position + position + (trits[2 * k +: 2] == 2'b01 ? {{bits}}'d2 : trits[2 * k +: 2] == 2'b10 ? {{bits}}'d0 : {{bits}}'d1);
                end
            endfunction

            initial begin
                in_use = {{entries}}'b0;
                for (i = 0; i < {{entries}}; i = i + 1) begin
                    cells[i] = 18'b0;
                    tags[i] = 16'b0;
                end
            end

            assign DATA = cells[entry];
            assign TAG = {1'b0, in_use[entry], tags[entry]};

            always @(posedge CLK[0]) begin
                if (CLEAR == 2'b01) in_use <= {{entries}}'b0;
                else begin
                    if (WRITE == 2'b01) begin
                        cells[entry] <= DATA_IN;
                        tags[entry] <= TAG_IN[15:0];
                        in_use[entry] <= (TAG_IN[17:16] == 2'b01);
                    end
                    if (DROP == 2'b01) in_use[other] <= 1'b0;
                end
            end
        """;
    }

    /// <summary>The same tags once more, read at the row that the bus listener wants.</summary>
    /// <param name="trits">How many trits choose the row.</param>
    private static string CacheTagCopy(int trits)
    {
        int entries = Core.T3.Pow3(trits);
        int bits = trits == 5 ? 8 : 10;
        return $$"""
            // Behaviour, not gates: the tags of the cache memory beside it, with another way to read them.
            reg [15:0] tags [0:{{entries - 1}}];
            reg [{{entries - 1}}:0] in_use;
            wire [{{bits - 1}}:0] entry = position(INDEX);
            wire [{{bits - 1}}:0] other = position(LOOK);
            integer i;

            // Trits to a row number: -{{entries / 2}}..{{entries / 2}} becomes 0..{{entries - 1}}.
            function [{{bits - 1}}:0] position;
                input [{{(2 * trits) - 1}}:0] trits;
                integer k;
                begin
                    position = {{bits}}'d0;
                    for (k = {{trits - 1}}; k >= 0; k = k - 1)
                        position = position + position + position + (trits[2 * k +: 2] == 2'b01 ? {{bits}}'d2 : trits[2 * k +: 2] == 2'b10 ? {{bits}}'d0 : {{bits}}'d1);
                end
            endfunction

            initial begin
                in_use = {{entries}}'b0;
                for (i = 0; i < {{entries}}; i = i + 1) tags[i] = 16'b0;
            end

            assign TAG = {1'b0, in_use[other], tags[other]};

            always @(posedge CLK[0]) begin
                if (CLEAR == 2'b01) in_use <= {{entries}}'b0;
                else begin
                    if (WRITE == 2'b01) begin
                        tags[entry] <= TAG_IN[15:0];
                        in_use[entry] <= (TAG_IN[17:16] == 2'b01);
                    end
                    if (DROP == 2'b01) in_use[other] <= 1'b0;
                end
            end
        """;
    }

    /// <summary>One group of the large page guard. The rights are flip-flops, because CLEAR takes all of them at once.</summary>
    private const string GuardSram =
        """
            // Behaviour, not gates: 27 rows with a right, a tag and a frame. ENTRY and FRAME follow INDEX within the cycle.
            reg [17:0] tags [0:26];
            reg [23:0] frames [0:26];
            reg [53:0] rights;
            wire [4:0] entry = position(INDEX);
            wire [4:0] other = position(NEW_INDEX); // where a new entry goes
            integer i;

            // Trits to a row number: -13..13 becomes 0..26.
            function [4:0] position;
                input [5:0] trits;
                integer k;
                begin
                    position = 5'd0;
                    for (k = 2; k >= 0; k = k - 1)
                        position = position + position + position + (trits[2 * k +: 2] == 2'b01 ? 5'd2 : trits[2 * k +: 2] == 2'b10 ? 5'd0 : 5'd1);
                end
            endfunction

            initial begin
                rights = {27{2'b10}};
                for (i = 0; i < 27; i = i + 1) begin
                    tags[i] = 18'b0;
                    frames[i] = 24'b0;
                end
            end

            assign ENTRY = {tags[entry], rights[2 * entry +: 2]};
            assign FRAME = frames[entry];

            always @(posedge CLK[0]) begin
                if (CLEAR == 2'b01) rights <= {27{2'b10}};
                else if (WRITE == 2'b01) begin
                    rights[2 * other +: 2] <= NEW_ENTRY[1:0];
                    tags[other] <= NEW_ENTRY[19:2];
                    frames[other] <= NEW_FRAME;
                end
            end
        """;

    /// <param name="trits">How many trits of the address choose the row.</param>
    private static string RamBank(int trits)
    {
        int rows = (int)Math.Pow(3, trits);
        int bits = 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)rows - 1);
        return
        $$"""
            // Behaviour, not gates. A real board would have memory chips here.
            reg [17:0] cells [0:{{rows - 1}}];
            wire [{{bits - 1}}:0] entry = position(ROW);
            integer i;

            // Trits to a row number: -{{rows / 2}}..{{rows / 2}} becomes 0..{{rows - 1}}.
            function [{{bits - 1}}:0] position;
                input [{{(2 * trits) - 1}}:0] trits;
                integer k;
                begin
                    position = {{bits}}'d0;
                    for (k = {{trits - 1}}; k >= 0; k = k - 1)
                        position = position + position + position + (trits[2 * k +: 2] == 2'b01 ? {{bits}}'d2 : trits[2 * k +: 2] == 2'b10 ? {{bits}}'d0 : {{bits}}'d1);
                end
            endfunction

            initial for (i = 0; i < {{rows}}; i = i + 1) cells[i] = 18'b0;

            assign Q = (SELECT == 2'b01 && READ == 2'b01) ? cells[entry] : 18'bz;

            always @(posedge CLK[0])
                if (SELECT == 2'b01 && WRITE == 2'b01) cells[entry] <= D;
        """;
    }

    private const string Rom =
        """
            // Behaviour, not gates. Tryte n of the array is n - 9841 trytes from the centre, where the processor starts.
            parameter FILE = "rom.hex";
            reg [17:0] cells [0:19682];
            reg [8 * 256 - 1:0] name;
            integer i;

            // Trits to a row number: -3280..3280 becomes 0..6560.
            function [14:0] position;
                input [15:0] trits;
                integer k;
                begin
                    position = 15'd0;
                    for (k = 7; k >= 0; k = k - 1)
                        position = position + position + position + (trits[2 * k +: 2] == 2'b01 ? 15'd2 : trits[2 * k +: 2] == 2'b10 ? 15'd0 : 15'd1);
                end
            endfunction

            initial begin
                for (i = 0; i < 19683; i = i + 1) cells[i] = 18'b0;
                name = FILE;
        `ifndef SYNTHESIS
                if ($value$plusargs("rom=%s", name)) begin end
        `endif
                $readmemh(name, cells);
            end

            assign Q0 = (SELECT[1:0] == 2'b01 && READ == 2'b01) ? cells[position(ROW0) * 15'd3] : 18'bz;
            assign Q1 = (SELECT[3:2] == 2'b01 && READ == 2'b01) ? cells[position(ROW1) * 15'd3 + 15'd1] : 18'bz;
            assign Q2 = (SELECT[5:4] == 2'b01 && READ == 2'b01) ? cells[position(ROW2) * 15'd3 + 15'd2] : 18'bz;
        """;

    public const string BenchTemplate =
        """
        // Test bench: runs the program in the ROM file until HLT and prints what the processor and the RAM then hold.
        //
        //   vvp bench +rom=program.rom.hex [+waits=2] [+cfg=0] [+limit=2000000]
        //
        // waits is 0 to 8 extra cycles per bus transaction, cfg the value of the CFG register after reset (0 to 121).
        module testbench;
            reg [1:0] clock;
            reg [1:0] reset;
            reg [9:0] cfg;
            reg [3:0] waits;
            wire [1:0] halted;
            wire [1:0] retire;
            integer cycles, instructions, limit, value, i;

            @TOP@ dut (.CFG(cfg), .WAITS(waits), .CLK(clock), .RST(reset), .HALTED(halted), .RETIRE(retire));

            // Up to 18 trits as a number. Anything that is not a trit gives a number no word can hold.
            function integer number;
                input [35:0] trits;
                integer k;
                begin
                    number = 0;
                    for (k = 17; k >= 0; k = k - 1)
                        number = number * 3 + (trits[2 * k +: 2] === 2'b01 ? 1 : trits[2 * k +: 2] === 2'b10 ? -1 : 0);
                    for (k = 17; k >= 0; k = k - 1)
                        if (trits[2 * k +: 2] !== 2'b00 && trits[2 * k +: 2] !== 2'b01 && trits[2 * k +: 2] !== 2'b10) number = 999999999;
                end
            endfunction

            // A small number as five trits.
            function [9:0] trits;
                input integer number;
                integer k, rest;
                begin
                    rest = number + 121; // now every digit is one too high, and none is negative
                    for (k = 0; k < 5; k = k + 1) begin
                        trits[2 * k +: 2] = (rest % 3 == 0) ? 2'b10 : (rest % 3 == 1) ? 2'b00 : 2'b01;
                        rest = rest / 3;
                    end
                end
            endfunction

            // One clock cycle: -, 0, +, 0. Everything has settled when the clock rises.
            task cycle;
                begin
                    if (retire == 2'b01) instructions = instructions + 1;
                    #5 clock = 2'b00;
                    #5 clock = 2'b01;
                    #5 clock = 2'b00;
                    #5 clock = 2'b10;
                    #1;
                end
            endtask

            initial begin
                if (!$value$plusargs("waits=%d", value)) value = 2;
                waits = trits(value - 4);
                if (!$value$plusargs("cfg=%d", value)) value = 0;
                cfg = trits(value);
                if (!$value$plusargs("limit=%d", limit)) limit = 2000000;
                clock = 2'b10;
                reset = 2'b01;
                cycle;
                reset = 2'b10;
                #1;
                instructions = 0;
                for (cycles = 0; halted !== 2'b01 && cycles < limit; cycles = cycles + 1) cycle;
                if (halted !== 2'b01) $display("NO HLT");
                $display("CYCLES %0d", cycles);
                // Instructions in front of HLT may still be writing.
                repeat (@AFTER@) cycle;
                $display("INSTRUCTIONS %0d", instructions);
        @REGISTERS@
                for (i = 0; i < 531441; i = i + 1) begin
        @MEMORY@
                end
                for (i = 0; i < 1594323; i = i + 1) begin
        @UPPER@
                end
                $finish;
            end
        endmodule

        """;
}
