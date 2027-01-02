using TernarySim.Hardware.Cpu;

namespace TernarySim.Hardware;

internal static partial class PinTexts
{
    /// <summary>Signals inside the processor that mean the same in every stage. Those of the decoder come from <see cref="ControlTable"/>.</summary>
    private static readonly Dictionary<string, string> Pipeline = CreatePipeline();

    private static readonly Dictionary<string, string> CachePins = new Dictionary<string, string>
    {
        ["ENABLE"] = "+ while the cache is switched on in CFG. At - everything goes over the bus.",
        ["ADDRESS"] = "The address in memory of the first tryte that is wanted.",
        ["CLEAR"] = "+ makes the cache forget everything at the next clock edge.",
        ["BUS_DONE"] = "+ in the cycle in which the bus has finished the transaction of this cache.",
        ["BUS_DATA"] = "Three trytes from the bus. They are right while BUS_DONE is +.",
        ["DATA"] = "The answer: from the cache after a hit, otherwise straight from the bus.",
        ["READY"] = "+ when the answer is there: at once after a hit, otherwise with BUS_DONE.",
        ["HIT"] = "+ when the cache has all trytes that are wanted. The bus is not needed then.",
        ["MISS"] = "+ when it should have them but does not. Three trytes come over the bus and are kept.",
        ["LOOK_INDEX0"] = "The entry of bank - that the bus listener means.",
        ["LOOK_INDEX1"] = "The entry of bank 0 that the bus listener means.",
        ["LOOK_INDEX2"] = "The entry of bank + that the bus listener means.",
        ["LOOK_TAG0"] = "The tag that the bus listener looks for in bank -.",
        ["LOOK_TAG1"] = "The tag that the bus listener looks for in bank 0.",
        ["LOOK_TAG2"] = "The tag that the bus listener looks for in bank +.",
        ["DROP0"] = "+ when another chip writes a tryte that belongs into bank -. The entry leaves if its tag is the same.",
        ["DROP1"] = "+ when another chip writes a tryte that belongs into bank 0.",
        ["DROP2"] = "+ when another chip writes a tryte that belongs into bank +.",
    };

    private static readonly Dictionary<string, string> CacheAddressPins = new Dictionary<string, string>
    {
        ["ADDRESS"] = "The address of the first tryte that is wanted.",
        ["INDEX0"] = "The entry to look at in bank -.",
        ["INDEX1"] = "The entry to look at in bank 0.",
        ["INDEX2"] = "The entry to look at in bank +.",
        ["TAG0"] = "The rest of the address for bank -. An entry holds the right tryte only if its tag is the same.",
        ["TAG1"] = "The rest of the address for bank 0.",
        ["TAG2"] = "The rest of the address for bank +.",
        ["IN_RANGE"] = "+ when the address lies in memory that this cache keeps.",
        ["LANE"] = "The lowest trit of the address: which bank has the first tryte.",
    };

    private static readonly Dictionary<string, string> CacheBankPins = new Dictionary<string, string>
    {
        ["INDEX"] = "Which entry of the bank is used.",
        ["TAG"] = "The rest of the wanted address. The bank compares it with the tag that the entry holds.",
        ["D"] = "The tryte to keep.",
        ["WRITE"] = "+ stores D and TAG in the entry at the clock edge.",
        ["CLEAR"] = "+ makes all entries empty at the clock edge.",
        ["HIT"] = "+ when the entry is in use and its tag is the wanted one.",
        ["Q"] = "The tryte in the entry. It counts only while HIT is +.",
        ["LOOK_INDEX"] = "The entry that the bus listener means.",
        ["LOOK_TAG"] = "The tag that it looks for.",
        ["DROP"] = "+ while another chip writes. If the tag is the same, the entry is empty after the clock edge.",
    };

    private static readonly Dictionary<string, string> TurnPins = new Dictionary<string, string>
    {
        ["LANE"] = "How far to turn: the lowest trit of the address.",
        ["D"] = "Three pieces that come in, lowest first.",
        ["Q"] = "The same three pieces, turned into their new order.",
    };

    private static readonly Dictionary<string, string> StoreUpdatePins = new Dictionary<string, string>
    {
        ["STORES"] = "+ in the cycle in which a store to memory is finished.",
        ["NEEDED"] = "+ when the store writes the tryte of this bank.",
        ["HIT"] = "+ when the bank holds a copy of that tryte.",
        ["TAG"] = "The upper part of the address. It tells whether the place can be written at all; ROM cannot.",
        ["UPDATE"] = "+ writes the new tryte into the copy as well.",
    };

    /// <summary>Texts for the parts inside U1, and for U1 itself.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> InProcessor = new Dictionary<string, Dictionary<string, string>>
    {
        ["T18"] = new Dictionary<string, string>
        {
            ["IRQ"] = "Interrupt request, from U9: + when an enabled line waits. The processor takes it between two instructions if its flag I is +.",
            ["VEC"] = "The vector number of the interrupt, from U9. It counts only while IRQ is +.",
            ["HOLD"] = "+ asks for the bus. It comes from U12, U16 or U19. The program goes on as long as its caches have what it needs.",
            ["HLDA"] = "+ when the processor has let go of A, RW and SIZE, so that another chip can drive them. It answers HOLD, as soon as no transaction is under way.",
            ["STOP"] = "+ asks the processor to stop between two instructions. It comes from the debug connector J2.",
            ["STOPPED"] = "+ when the pipeline is empty and nothing moves on the bus. It answers STOP.",
            ["LENT"] = "+ while the processor does not use the bus itself: another chip has it, or the debug connector has stopped everything.",
            ["CFLUSH"] = "+ empties both caches at the next clock edge, because the host bridge may have written anywhere. U2 drives it.",
            ["CDROP"] = "+ while another chip writes over the bus. The caches drop what they have of the trytes at A. U2 drives it.",
            ["SIZE"] = "How much moves at once: - one tryte, 0 a word, + three trytes. While another chip writes, it tells the bus listener how much to drop.",
            ["CFG"] = "Five switches of the board, copied into the register CFG during a reset: pipelining, forwarding, prediction, instruction cache, data cache.",
            ["D"] = "The data wires of the bus, three trytes. The processor drives them only while RW is -, and reads them otherwise.",
            ["A"] = "The address on the bus: a place in memory or the number of a port. The processor lets go of it while HLDA is +, and reads along what another chip writes.",
        },
        ["Core"] = new Dictionary<string, string>
        {
            ["INSTR"] = "Three trytes from the instruction cache or the bus: the instruction at FETCH_ADDRESS and what follows it.",
            ["INSTR_READY"] = "+ when INSTR is there.",
            ["LOAD"] = "The word that a load or a port read brings, from the data cache or the bus.",
            ["DATA_READY"] = "+ when the access of the Memory stage is finished.",
            ["VEC"] = "The vector number of the interrupt. It counts only while IRQ is +.",
            ["SWITCHES"] = "The five switches of the board. They go into CFG during a reset.",
            ["FETCH"] = "+ while Fetch wants an instruction.",
            ["FETCH_ADDRESS"] = "The address in memory of that instruction.",
            ["ADDRESS"] = "The address of the load, the store or the port access.",
            ["ICACHE"] = "+ while the instruction cache is switched on.",
            ["DCACHE"] = "+ while the data cache may answer. SWP and a word in two pages always go past it.",
            ["CLEAR"] = "+ empties both caches: a program has written + to trit 8 of CFG.",
            ["STOP"] = "+ asks for a stop between two instructions.",
            ["STOPPED"] = "+ when the pipeline is empty and STOP is +.",
            ["LENT"] = "+ while another chip has the bus. A page border is not crossed then, and nothing counts as stopped.",
            ["MEMORY_WAITS"] = "+ while the Memory stage waits for the cache or the bus.",
        },
        ["BusUnit"] = new Dictionary<string, string>
        {
            ["FETCH"] = "+ while the instruction cache asks for the bus.",
            ["FETCH_ADDRESS"] = "The address of the instruction.",
            ["DATA_SIZE"] = "How much the Memory stage moves: - one tryte, 0 a word.",
            ["TRIPLE"] = "+ after a miss of the data cache: three trytes are fetched, whatever DATA_SIZE says.",
            ["DATA_ADDRESS"] = "The address of the load, the store or the port access.",
            ["HOLD"] = "+ when another chip asks for the bus.",
            ["LENT"] = "+ while another chip has the bus. The drivers for A, RW and SIZE then let go, and neither Memory nor Fetch can begin anything.",
            ["STOP"] = "+ when the debug connector wants everything to stand still. Then the bus is not lent any more.",
            ["STOPPED"] = "+ when everything stands still. The wires are free for the connector.",
            ["MEMORY_WAITS"] = "+ while the Memory stage is not done with its access. What it has begun is finished before the bus is lent.",
            ["FETCH_DONE"] = "+ in the cycle in which the bus brings the instruction.",
            ["DATA_DONE"] = "+ in the cycle in which the access of the Memory stage is finished.",
            ["DATA"] = "What is on the data wires now, for both caches.",
        },
        ["BusLending"] = new Dictionary<string, string>
        {
            ["HOLD"] = "+ when another chip asks for the bus.",
            ["STOP"] = "+ when the debug connector wants everything to stand still. Then the bus is not lent any more.",
            ["GRANTED"] = "+ while the Memory stage has the bus.",
            ["MEMORY_WAITS"] = "+ while the Memory stage is not done with its access.",
            ["LENT"] = "+ while another chip has the bus.",
        },
        ["InstructionCache"] = new Dictionary<string, string>(CachePins)
        {
            ["READ"] = "+ while Fetch wants an instruction.",
            ["BUS_READ"] = "+ asks for the bus, because the cache cannot answer by itself.",
        },
        ["DataCache"] = new Dictionary<string, string>(CachePins)
        {
            ["ACCESS"] = "What the Memory stage wants: + read, 0 nothing, - write.",
            ["BUS_ACCESS"] = "What is asked of the bus: + read, - write, 0 nothing, because the cache has answered or nobody asks.",
        },
        ["BusListener"] = new Dictionary<string, string>
        {
            ["DROP"] = "+ while another chip writes into memory. At - the listener rests.",
            ["A"] = "The address on the bus. Another chip drives it now.",
            ["SIZE"] = "How much that chip writes: - one tryte, 0 a word, + three trytes.",
            ["INDEX0"] = "The entry to look at in bank -.",
            ["INDEX1"] = "The entry to look at in bank 0.",
            ["INDEX2"] = "The entry to look at in bank +.",
            ["TAG0"] = "The tag to look for in bank -.",
            ["TAG1"] = "The tag to look for in bank 0.",
            ["TAG2"] = "The tag to look for in bank +.",
            ["DROP0"] = "+ when a tryte of bank - is written.",
            ["DROP1"] = "+ when a tryte of bank 0 is written.",
            ["DROP2"] = "+ when a tryte of bank + is written.",
        },
        ["CacheAddress"] = CacheAddressPins,
        ["CacheAddressSmall"] = CacheAddressPins,
        ["CacheBank"] = CacheBankPins,
        ["CacheBankSmall"] = CacheBankPins,
        ["BanksToLanes9"] = TurnPins,
        ["LanesToBanks9"] = TurnPins,
        ["LanesToBanks1"] = TurnPins,
        ["StoreUpdate"] = StoreUpdatePins,
        ["StoreUpdateSmall"] = StoreUpdatePins,
        ["FetchStage"] = new Dictionary<string, string>
        {
            ["READY"] = "+ when INSTR is whole.",
            ["RUN"] = "+ allows a new fetch. It is - during STOP, during HLT and while a RET fetches its address.",
            ["ACCEPT"] = "+ when Decode has room for the next instruction.",
            ["RETURN"] = "+ when a RET has its address. It goes before all other jumps.",
            ["RETURN_TO"] = "The address that RET has taken from the stack.",
            ["REDIRECT"] = "+ when Execute sends the program somewhere else: a jump, a trap, or a wrong guess.",
            ["TARGET"] = "Where to go when REDIRECT is +.",
            ["PREDICT"] = "+ when the predictor in Decode guesses that a jump will be taken.",
            ["PREDICTED"] = "Where that jump leads.",
            ["SECOND"] = "+ while the rest of an instruction is read that reaches over the end of a page.",
            ["CROSSED"] = "The address behind such an instruction. It lies at the start of the next page.",
            ["IN_FLIGHT"] = "+ while a fetch that has begun still has the bus.",
            ["PHYSICAL"] = "The place in memory that belongs to the PC of a mapped program.",
            ["LOOKS"] = "+ while the page guard looks up the page of the PC. PHYSICAL is kept at the end of this cycle.",
            ["TRANSLATED"] = "+ while the kept place in memory is used in place of the PC.",
            ["READ"] = "+ while an instruction is wanted from memory.",
            ["ADDRESS"] = "Where in memory it is.",
            ["PC"] = "The program counter: the address of the instruction in Fetch.",
            ["NEXT"] = "The address behind that instruction: PC + 1, + 2 or + 3.",
            ["VALID"] = "+ when the instruction is there and is really wanted. Decode may take it.",
        },
        ["DecodeStage"] = new Dictionary<string, string>
        {
            ["INSTR"] = "The instruction in Decode, three trytes. The first tells the operation, the others may hold a number.",
        },
        ["RegisterFile"] = new Dictionary<string, string>
        {
            ["RA1"] = "Which register is read at port 1, from -4 (SP) to 4 (E).",
            ["RA2"] = "Which register is read at port 2, from -4 (SP) to 4 (E).",
            ["RD1"] = "What the register at port 1 holds. A value that is written in the same cycle is seen already.",
            ["RD2"] = "What the register at port 2 holds. A value that is written in the same cycle is seen already.",
            ["WE1"] = "+ writes WD1 into register WA1 at the clock edge.",
            ["WA1"] = "Which register takes the result.",
            ["WD1"] = "The result of the instruction in Writeback.",
            ["WE2"] = "+ writes WD2 into register WA2 at the clock edge. If both name the same register, port 1 wins.",
            ["WA2"] = "Which register takes the stepped address.",
            ["WD2"] = "The stepped address, for example the new SP after a POP.",
        },
        ["Predictor"] = new Dictionary<string, string>
        {
            ["ENABLE"] = "+ while prediction is switched on in CFG.",
            ["INDEX"] = "The lowest three trits of the address of the instruction. They choose one of 27 counters.",
            ["OFFSET"] = "How far the jump goes. Backwards is negative and usually means a loop.",
            ["LEARN"] = "+ when Execute knows how a conditional jump has ended. The counter is corrected at the clock edge.",
            ["LEARN_INDEX"] = "Which counter to correct.",
            ["LEARN_OLD"] = "What that counter held when the guess was made.",
            ["LEARN_TAKEN"] = "+ when the jump was really taken, - when not.",
            ["TAKE"] = "+ when the predictor guesses that the jump will be taken.",
            ["TARGET"] = "Where the jump would lead.",
            ["COUNTER"] = "The counter that was asked: + mostly taken, - mostly not, 0 undecided.",
        },
        ["HazardUnit"] = CreateHazards(),
        ["ExecuteStage"] = new Dictionary<string, string>
        {
            ["VALID"] = "+ when there is an instruction in Execute. - is a bubble, an empty place.",
            ["IRQ"] = "+ when an interrupt has taken the place of this instruction.",
            ["VECTOR"] = "The vector number of that interrupt.",
            ["A"] = "Operand A, as it was in the register file.",
            ["B"] = "Operand B, as it was in the register file.",
            ["SPECIAL"] = "The value of the special register that the instruction names.",
            ["FETCHING"] = "+ when the page guard was asked for an instruction, not for data.",
            ["TARGET"] = "Where the program goes on when LEAVES is +.",
            ["LEAVES"] = "+ when the program does not go on as Fetch expects: a jump, a trap or a wrong guess. Fetch and Decode are emptied.",
            ["RESULT_WORD"] = "The result for register rd.",
            ["ADDRESS"] = "The address for the Memory stage.",
            ["SECOND"] = "Operand B from its register, with newer values already in it.",
        },
        ["OperandSelect"] = new Dictionary<string, string>
        {
            ["A"] = "Operand A, as it was in the register file.",
            ["B"] = "Operand B, as it was in the register file.",
            ["LEFT"] = "The newest value of operand A.",
            ["SECOND"] = "The newest value of the register for operand B.",
            ["RIGHT"] = "What the ALU gets as B: that register, the number in the instruction, or a small step.",
        },
        ["Alu"] = new Dictionary<string, string>
        {
            ["OP"] = "The operation, numbered as in the instruction.",
            ["A"] = "The first operand.",
            ["B"] = "The second operand.",
            ["SIN"] = "The flag S from before. Only the decimal corrections DAA and DAS need it.",
            ["CIN"] = "The flag C from before. ADC and SBB add it.",
            ["Y"] = "The result.",
            ["S"] = "The new sign flag: +, 0 or - as the exact result is.",
            ["C"] = "The new carry flag: what did not fit into 18 trits.",
            ["SUM_S"] = "The sign of what the adder gives. DJNZ looks here whether the count is 0.",
        },
        ["MulDiv"] = new Dictionary<string, string>
        {
            ["START"] = "+ starts a calculation and stays until DONE.",
            ["OP"] = "MUL, MULH, DIV, MOD, MULW or DIVM, numbered as in the instruction.",
            ["OTHER"] = "The other half of the result: the low word next to MULH, the quotient next to MOD. MULW and DIVM keep both.",
            ["A"] = "The first operand, taken in the first cycle.",
            ["B"] = "The second operand, taken in the first cycle.",
            ["Y"] = "The result. It is right only while DONE is +.",
            ["S"] = "The new sign flag. It is right only while DONE is +.",
            ["C"] = "The new carry flag. It is right only while DONE is +.",
            ["DONE"] = "+ in the last cycle of the calculation.",
            ["ZERODIV"] = "+ together with DONE when the divisor is 0. It becomes a trap.",
        },
        ["ConditionCheck"] = new Dictionary<string, string>
        {
            ["YES"] = "+ when the flags fulfil the condition, - when not.",
        },
        ["BranchUnit"] = new Dictionary<string, string>
        {
            ["REGISTER"] = "The target of a jump through a register.",
            ["COUNT_SIGN"] = "The sign of the count of DJNZ after 1 was taken away. At 0 the loop is over.",
            ["TAKEN"] = "+ when the program really jumps.",
            ["WRONG"] = "+ when the predictor has guessed wrong: Fetch must begin again at TARGET.",
            ["TARGET"] = "Where the program goes on: the target of the jump, or NEXT when it is not taken.",
            ["CONDITIONAL"] = "+ for a jump that depends on something. Only from these the predictor learns.",
        },
        ["PrivilegeCheck"] = new Dictionary<string, string>
        {
            ["FORBIDDEN"] = "+ when an ordinary program tries what only the kernel and trusted programs may do. It becomes a trap.",
        },
        ["TrapUnit"] = new Dictionary<string, string>
        {
            ["VALID"] = "+ when there is an instruction in Execute.",
            ["IRQ"] = "+ when an interrupt has taken the place of this instruction.",
            ["VECTOR"] = "The vector number of that interrupt.",
            ["NUMBER"] = "The number behind INT in the instruction.",
            ["FORBIDDEN"] = "+ when the program may not do this.",
            ["FETCHING"] = "+ when the page guard was asked for an instruction, not for data.",
            ["TRAP"] = "+ when the program must go to a trap or interrupt handler.",
            ["NUMBER_OUT"] = "The vector number: which handler.",
            ["AFTER"] = "+ when the program shall go on behind this instruction, as after INT; - when with the instruction itself.",
            ["ADDRESS"] = "The address of the handler: IVEC + 9 times the vector number.",
        },
        ["EffectGate"] = new Dictionary<string, string>
        {
            ["INDEX"] = "Which special register is written, from -4 to 4. CFG needs a fresh start of Fetch.",
            ["WRONG_GUESS"] = "+ when the predictor has guessed wrong.",
            ["LEAVES"] = "+ when the program does not go on as Fetch expects. Fetch and Decode are emptied.",
        },
        ["ResultSelect"] = new Dictionary<string, string>
        {
            ["SPECIAL"] = "The value of a special register, for MFS.",
            ["ALU"] = "The result of the ALU.",
            ["ALU_S"] = "The sign flag of the ALU.",
            ["ALU_C"] = "The carry flag of the ALU.",
            ["MULDIV"] = "The result of the multiplier and divider.",
            ["MULDIV_S"] = "Its sign flag.",
            ["MULDIV_C"] = "Its carry flag.",
            ["Y"] = "The one that this instruction needs.",
            ["S"] = "The new sign flag that goes with it.",
            ["C"] = "The new carry flag that goes with it.",
        },
        ["SpecialRegisters"] = new Dictionary<string, string>
        {
            ["COMMIT"] = "+ when the instruction in Execute finishes in this cycle. Only then it may change a special register.",
            ["TRAP"] = "+ when a trap or an interrupt is taken now: PC and flags are saved, and the kernel gets the processor.",
            ["TRAP_PAGE"] = "The page of an access that was refused, otherwise 0. It goes into CAUSE.",
            ["PC"] = "The address of the instruction that the trap belongs to.",
            ["INDEX"] = "Which special register, from -4 to 4.",
            ["DATA"] = "The word that MTS writes.",
            ["READ"] = "The value of the special register that INDEX names.",
            ["FLAGS"] = "The four flags, lowest first: S sign, C carry, I interrupts allowed, M mode (- kernel, 0 trusted, + ordinary program).",
            ["ICACHE"] = "+ while the instruction cache is switched on.",
            ["DCACHE"] = "+ while the data cache is switched on.",
            ["PREDICTION"] = "+ while prediction is switched on.",
            ["WRITE_FRAME"] = "+ when an instruction writes FRAME, the frame for the next entry of the page guard.",
            ["WRITE_GUARD"] = "+ when an instruction writes CAUSE, which means an entry for the page guard.",
            ["CLEAR_CACHES"] = "+ when an instruction writes + to trit 8 of CFG: both caches are emptied.",
        },
        ["PageGuard"] = new Dictionary<string, string>
        {
            ["CHECK"] = "+ when a load or a store has to be judged now.",
            ["CHECK_FETCH"] = "+ when the page of an instruction is looked up now.",
            ["PAGE"] = "The page that is asked for: the address without its lowest six trits.",
            ["WRITE"] = "+ writes an entry at the clock edge: NEW_PAGE with NEW_RIGHT and the kept frame.",
            ["NEW_RIGHT"] = "The right of the new entry: + read and write, 0 read only. - empties all entries.",
            ["NEW_PAGE"] = "The page of the new entry.",
            ["WRITE_FRAME"] = "+ keeps NEW_FRAME for the entries that are written from now on.",
            ["NEW_FRAME"] = "The frame, the place in memory, for the next entries.",
            ["KNOWN"] = "+ when an entry holds the page.",
            ["FRAME"] = "The frame of that page. It counts only while KNOWN is +.",
            ["REFUSED"] = "+ when a load or a store is not allowed.",
            ["REFUSED_ANY"] = "+ when a load, a store or a fetch is not allowed. The instruction traps.",
        },
        ["Translation"] = new Dictionary<string, string>
        {
            ["CHECK"] = "+ when the Memory stage has an access that the page guard must judge.",
            ["PC"] = "The program counter: the virtual address of the next instruction.",
            ["FRAME"] = "The frame that the page guard has found.",
            ["INSTR_READY"] = "+ when INSTR is there.",
            ["DATA_READY"] = "+ when the bus or the cache has finished an access.",
            ["LOAD"] = "The word that has arrived for a load.",
            ["PHYSICAL"] = "The place in memory that belongs to the virtual address. It replaces the address in the register before Memory.",
            ["TRANSLATE"] = "+ when that register takes PHYSICAL at the clock edge.",
            ["FETCH_FROM"] = "The place in memory that belongs to the PC.",
            ["INSTR_OUT"] = "The instruction, put together again when it was read in two pieces.",
            ["CROSSED"] = "The address behind an instruction that reaches over the end of a page.",
            ["LOAD_OUT"] = "The loaded word, put together again when its trytes lie in two pages.",
            ["STORE_OUT"] = "The word to store. For the second page its upper tryte moves down.",
            ["SIZE_OUT"] = "How much is moved now: - one tryte, 0 a word. A word in two pages goes one tryte at a time.",
            ["PAGE"] = "The page that the guard is asked for.",
            ["PAGE_FOR_TRAP"] = "The same page, for the register CAUSE.",
            ["ACROSS"] = "+ when a word lies in two pages and the program has no virtual addresses. It goes past the data cache.",
            ["ASKS_FIRST"] = "+ until the guard has been asked for the first of these two pages. So long nothing goes out to memory.",
            ["LOOKS_FOR_DATA"] = "+ while the page of a load or a store is looked up.",
            ["LOOKS_FOR_FETCH"] = "+ while the page of an instruction is looked up.",
            ["LOOKS"] = "+ while pages are looked up, - while the place is known and memory is used.",
            ["ACCESSING"] = "+ while the place in memory is known and used.",
            ["FOR_FETCH"] = "+ when the work is for Fetch, - when it is for the Memory stage or when no mapped program runs.",
            ["SECOND_FETCH"] = "+ while the rest of an instruction is read that reaches over the end of a page.",
            ["MAY_READ"] = "+ when Fetch may go to memory. A mapped program has to look up its page first.",
            ["INSTR_READY_OUT"] = "+ when the whole instruction is there, with both pieces.",
            ["DATA_READY_OUT"] = "+ when the whole access is finished, with both pieces.",
        },
        ["MemoryStage"] = new Dictionary<string, string>
        {
            ["READY"] = "+ when the cache or the bus has finished the access.",
            ["DATA"] = "The word that has arrived.",
            ["REFUSED"] = "+ when the page guard does not allow the access.",
            ["LOOKS"] = "+ while the page of the address is looked up. Nothing may reach the bus yet.",
            ["WRITES_BASE"] = "+ when the instruction writes a second register. Without an access it is MULW or DIVM.",
            ["STORE"] = "The value for a store. With MULW and DIVM it is their other result.",
            ["RESULT"] = "What Execute has worked out. With DOT these are 18 products, one in each trit, and their sum is wanted.",
            ["LOADED"] = "The loaded word, or the other result of MULW and DIVM. After a load of one tryte its upper half is 0.",
            ["REQUEST"] = "What the stage wants from the cache or the bus: + read, 0 nothing, - write.",
            ["WAITS"] = "+ while the access is not finished. All stages wait with it.",
            ["RETURN"] = "+ when the address of a RET has arrived. Fetch goes on there.",
        },
        ["WritebackStage"] = new Dictionary<string, string>
        {
            ["VALID"] = "+ when there is an instruction in Writeback.",
            ["MOVES"] = "+ when the pipeline moves on in this cycle.",
            ["VALUE"] = "The value for register rd: the loaded word or the result.",
        },
        ["PipelineControl"] = new Dictionary<string, string>
        {
            ["D_VALID"] = "+ when there is an instruction in Decode.",
            ["X_VALID"] = "+ when there is an instruction in Execute.",
            ["M_VALID"] = "+ when there is an instruction in Memory.",
            ["W_VALID"] = "+ when there is an instruction in Writeback.",
            ["HAZARD"] = "+ when the instruction in Decode must wait for a value.",
            ["X_BUSY"] = "+ while the multiplier or divider still works.",
            ["M_WAITS"] = "+ while the access in Memory is not finished.",
            ["X_LEAVES"] = "+ when Execute sends the program somewhere else.",
            ["M_RET"] = "+ while a RET in Memory fetches its address. Fetch waits for it.",
            ["GUESS"] = "+ when the predictor guesses that the jump in Decode is taken.",
            ["ASLEEP"] = "+ after HLT, until an interrupt comes.",
            ["I"] = "The flag I: + allows interrupts.",
            ["D_HALT"] = "+ when the instruction in Decode is HLT. An interrupt never takes its place.",
            ["X_LIVE"] = "+ when the instruction in Execute really counts.",
            ["X_SEI"] = "+ when Execute has EI or DI. An interrupt waits until it is done.",
            ["X_MTS"] = "+ when Execute writes a special register. An interrupt waits until it is done.",
            ["X_ACCESS"] = "What the instruction in Execute will do in memory or at a port: + read, 0 nothing, - write.",
            ["X_MEMORY"] = "Where it will do it: + memory, - ports.",
            ["M_ACCESS"] = "What the instruction in Memory does: + read, 0 nothing, - write.",
            ["M_MEMORY"] = "Where it does it: + memory, - ports.",
            ["MAY_READ"] = "+ when Fetch may go to memory. A mapped program has to look up its page first.",
            ["QUIET"] = "+ when a mapped program runs, the pipeline is empty and nothing stops the next fetch.",
            ["RUN"] = "+ allows Fetch to begin a new fetch.",
            ["ACCEPT"] = "+ when Decode has room for the next instruction.",
            ["LOAD_DECODE"] = "+ when the register between Fetch and Decode takes something new at the clock edge.",
            ["ISSUE"] = "+ sends an instruction or an interrupt from Decode to Execute. At - a bubble follows.",
            ["TAKE_IRQ"] = "+ when an interrupt goes to Execute in place of an instruction.",
            ["MOVE_EXECUTE"] = "+ when Execute is ready for something new.",
            ["MOVE_MEMORY"] = "+ when Memory and Writeback move on. - while an access is not finished.",
            ["REDIRECT"] = "+ when Fetch must begin again at the address from Execute.",
            ["PREDICT"] = "+ when Fetch follows the guess of the predictor.",
            ["STOP"] = "+ asks for a stop between two instructions.",
            ["STOPPED"] = "+ when the pipeline is empty and STOP is +.",
            ["LENT"] = "+ while another chip has the bus. A page border is not crossed then, and nothing counts as stopped.",
        },
        ["FetchDecodeRegister"] = Register("Decode"),
        ["DecodeExecuteRegister"] = Register("Execute"),
        ["ExecuteMemoryRegister"] = Register("Memory",
            ("PHYSICAL", "The place in memory that belongs to a virtual address. It takes the place of ADDRESS when TRANSLATE is +."),
            ("TRANSLATE", "+ replaces ADDRESS by PHYSICAL at the clock edge, while everything else stays.")),
        ["MemoryWritebackRegister"] = Register("Writeback"),
    };

    private static Dictionary<string, string> Register(string stage, params (string Pin, string Text)[] more)
    {
        Dictionary<string, string> texts = new Dictionary<string, string>
        {
            ["LOAD"] = "+ when the register takes new values at the clock edge. At - it keeps what it has, because the stage behind it waits.",
            ["VALID"] = $"+ when there is an instruction for {stage}. - is a bubble, an empty place.",
            ["PC"] = $"The address of the instruction in {stage}.",
            ["INSTR"] = $"The instruction in {stage}, three trytes as they were read.",
        };
        foreach ((string pin, string text) in more)
        {
            texts.Add(pin, text);
        }
        return texts;
    }

    private static Dictionary<string, string> CreatePipeline()
    {
        Dictionary<string, string> texts = ControlTable.Signals.ToDictionary((ControlSignal s) => s.Name, (ControlSignal s) => s.Summary);
        // Better words where the short ones of the decoder say too little.
        texts["USES1"] = "+ when the instruction needs operand A. Only then it has to wait for it.";
        texts["USES2"] = "+ when the instruction needs the second register. Only then it has to wait for it.";
        texts["ALU_OP"] = "The operation for the ALU or the multiplier, numbered as in the instruction.";
        texts["STEP"] = "A small number, -2 to 2, that is added to an address or a count.";
        texts["SETS_FLAGS"] = "+ when the instruction changes the flags S and C.";
        texts["WRITES_RD"] = "+ when the result goes into register rd.";
        texts["WRITES_BASE"] = "+ when the stepped address goes back into its register, as PUSH and POP do with SP.";
        texts["ACCESS"] = "What the instruction does in memory or at a port: + read, 0 nothing, - write.";
        texts["SIZE"] = "How much it moves: - one tryte, 0 a word. + stands for DOT, which moves nothing but wants its trits added up.";
        texts["MEMORY"] = "Where it does that: + memory, - ports.";
        texts["ADDRESS_A"] = "+ when the address is operand A as it was before the step.";
        texts["JUMP"] = "+ for JMP and CALL.";
        texts["VIA_REGISTER"] = "+ when the target of the jump stands in a register, - when it is a distance.";
        texts["CALL"] = "+ for CALL, which also puts the return address on the stack.";
        texts["RET"] = "+ for RET. The loaded word becomes the new PC.";
        texts["BR3"] = "+ for BR3, the jump with three ways.";
        texts["DJNZ"] = "+ for DJNZ, which counts down and jumps until the count is 0.";
        texts["SET"] = "+ for SET, which stores a condition as 1 or 0. - reads a special register.";
        texts["INT"] = "+ for INT, a trap that the program asks for.";
        texts["ILLEGAL"] = "+ when this is no instruction at all. It becomes trap -1.";
        texts["RETI"] = "+ for RETI, the way back from a trap.";
        texts["SEI"] = "+ for EI and DI, which allow and forbid interrupts.";
        texts["MTS"] = "+ for MTS, which writes a special register.";
        texts["HALT"] = "+ for HLT: sleep until an interrupt comes.";

        (string Pin, string Text)[] more =
        [
            ("INSTR", "The instruction, three trytes. The first tells the operation, the others may hold a number."),
            ("NEXT", "The address behind the instruction, where the program goes on without a jump."),
            ("PC", "The address of the instruction."),
            ("IMM", "The number that stands in the instruction, widened to 18 trits."),
            ("A", "Operand A from the register file."),
            ("B", "The second register from the register file."),
            ("CC", "The condition of the instruction, from -4 to 4: always, equal, less and so on."),
            ("S", "The sign flag: +, 0 or - as the last result was."),
            ("C", "The carry flag of the last addition or subtraction."),
            ("YES", "+ when the condition is fulfilled."),
            ("SOURCE1", "The number of the register for operand A, from -4 (SP) to 4 (E)."),
            ("SOURCE2", "The number of the second register, from -4 (SP) to 4 (E)."),
            ("PREDICTED", "+ when the predictor has guessed that this jump is taken."),
            ("COUNTER", "What the counter of the predictor held at that time. It is needed to correct it."),
            ("IRQ", "+ when an interrupt takes the place of an instruction."),
            ("VECTOR", "The vector number of that interrupt."),
            ("RESULT_WORD", "The result of the instruction."),
            ("ADDRESS", "The address of the load, the store or the port access."),
            ("STORE", "The word to write."),
            ("LOADED", "The word that came from memory or a port."),
            ("IS_LOAD", "+ when the instruction loads something. Then LOADED counts, otherwise RESULT."),
            ("BASE", "The register that takes the stepped address, from -4 (SP) to 4 (E)."),
            ("SWAP", "+ for SWP, which reads a word and writes another one in its place."),
            ("CHECK", "+ when the page guard has to agree to the access."),
            ("VALID", "+ when there is an instruction here. - is a bubble, an empty place."),
            ("IN_FLIGHT", "+ while a fetch over the bus has begun and is not finished. It must run to its end."),
            ("ALLOWED", "- when the page guard refuses the access, and while it is still asked for the first of two pages. Nothing may then happen on the bus."),
            ("REFUSED", "+ when the page guard refuses an access. The instruction traps."),
            ("PAGE_KNOWN", "+ when the guard knows the page, so that only the right to write was missing."),
            ("GUARDED", "+ while the page guard judges every load and store of the program that runs."),
            ("ORDINARY", "+ while an ordinary program runs. It may not use ports and some instructions."),
            ("MAP", "+ while trit 6 of CFG is on: programs use virtual addresses."),
            ("MAPPED", "+ while a program with virtual addresses runs. In the kernel it is -."),
            ("STARTED", "+ when a mapped program has begun a fetch or an access that must run to its end."),
            ("QUIET", "+ when the pipeline is empty and the next fetch of a mapped program may begin."),
            ("MEMORY_WAITS", "+ while the access in the Memory stage is not finished."),
            ("PIPE", "+ while pipelining is on. At - a new instruction is fetched only when the last one is done."),
            ("FORWARDING", "+ while forwarding is on: new values go straight to Execute, without the way through the register file."),
            ("ASLEEP", "+ after HLT, until an interrupt comes."),
            ("EPC", "The special register EPC: where the program goes on after a trap."),
            ("IVEC", "The special register IVEC: where the table of the trap handlers lies."),
            ("SWITCHES", "The five switches of the board. They go into CFG during a reset."),
            ("STOP", "+ asks the processor to stop between two instructions."),
            ("FORWARD_A", "Where the newest operand A is: + in Memory, - in Writeback, 0 in the register file."),
            ("FORWARD_B", "Where the newest operand B is: + in Memory, - in Writeback, 0 in the register file."),
            ("STEPPED_A", "+ when operand A is the stepped address in Writeback and not its result."),
            ("STEPPED_B", "+ when operand B is the stepped address in Writeback and not its result."),
            ("FROM_MEMORY", "The result of the instruction in Memory."),
            ("FROM_WRITEBACK", "The value of the instruction in Writeback."),
            ("FROM_STEP", "The stepped address of the instruction in Writeback."),
            ("ZERO_DIVIDE", "+ when a division by 0 was tried."),
            ("BUSY", "+ while the multiplier or divider still works. Fetch, Decode and Execute wait."),
            ("LIVE", "+ when the instruction in Execute really counts: it is there, and neither refused nor replaced by an interrupt."),
            ("NEW_S", "The new sign flag."),
            ("NEW_C", "The new carry flag."),
            ("COMPLETES", "+ when the instruction leaves Execute without a trap."),
            ("DO_ACCESS", "What it really does in memory or at a port: + read, 0 nothing, - write."),
            ("DO_CHECK", "+ when the page guard has to judge that access."),
            ("DO_WRITE_RD", "+ when it really writes register rd."),
            ("DO_WRITE_BASE", "+ when it really writes the stepped address back."),
            ("DO_FLAGS", "+ when it really changes the flags S and C."),
            ("DO_RET", "+ when it is a RET whose condition is fulfilled."),
            ("TRAP", "+ when the program must go to a trap or interrupt handler."),
            ("TRAP_NUMBER", "The vector number: which handler."),
            ("TRAP_AFTER", "+ when the program shall go on behind this instruction, as after INT; - when with the instruction itself."),
            ("TAKEN", "+ when the program really jumps."),
            ("LEARNS", "+ when the predictor can learn from this jump."),
        ];
        foreach ((string pin, string text) in more)
        {
            texts.Add(pin, text);
        }
        return texts;
    }

    /// <summary>The hazard unit asks the same four questions about three stages.</summary>
    private static Dictionary<string, string> CreateHazards()
    {
        Dictionary<string, string> texts = new Dictionary<string, string>
        {
            ["X_SIZE"] = "+ when the instruction in Execute is DOT. Its sum is worked out in the Memory stage and comes as late as a loaded word.",
            ["X_LOADS"] = "+ when the instruction in Execute loads something. Its value comes too late to be passed on at once.",
            ["STALL"] = "+ when the instruction in Decode has to wait for a value.",
            ["X_SOURCE1"] = "The number of the register for operand A of the instruction in Execute.",
            ["X_SOURCE2"] = "The number of the second register of the instruction in Execute.",
            ["X_USES1"] = "+ when the instruction in Execute needs operand A.",
            ["X_USES2"] = "+ when the instruction in Execute needs the second register.",
            ["FORWARD1"] = "Where the newest operand A is: + in Memory, - in Writeback, 0 in the register file.",
            ["FORWARD2"] = "Where the newest operand B is: + in Memory, - in Writeback, 0 in the register file.",
            ["STEPPED1"] = "+ when operand A is the stepped address in Writeback and not its result.",
            ["STEPPED2"] = "+ when operand B is the stepped address in Writeback and not its result.",
        };
        foreach ((string letter, string stage) in new[] { ("X", "Execute"), ("M", "Memory"), ("W", "Writeback") })
        {
            texts.Add(letter + "_WRITES_RD", $"+ when the instruction in {stage} will write its result into a register.");
            texts.Add(letter + "_RD", $"The number of that register, from -4 (SP) to 4 (E).");
            texts.Add(letter + "_WRITES_BASE", $"+ when the instruction in {stage} will write a stepped address back.");
            texts.Add(letter + "_BASE", $"The number of the register for that address, from -4 (SP) to 4 (E).");
        }
        return texts;
    }
}
