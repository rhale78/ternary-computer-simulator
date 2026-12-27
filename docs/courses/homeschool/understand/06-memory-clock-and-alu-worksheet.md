# Worksheet 6: The datapath

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

1. Draw the datapath: registers, ALU, memory, program counter, decode. Draw arrows for `ADD A, B`.

   *Room to draw: 8 cm*

2. How many trits has one register of the T18? ______ How many general registers does a program see (not counting the program counter and flags)? ______

3. A register holds `1T0` (that is 6). The ALU adds 1. What is in the register after the clock beat? ______

4. Why must the result of the ALU wait for the clock before it is stored?

   ______

5. After a compare, the flag `S` has three possible values. Name them and say what each means.

   ______

## Check-up

6. What does the program counter hold? ______

7. What does decode do? ______

8. Is a register a number? ______

## Answers

1. A picture with registers on one side, the ALU in the middle with two inputs from registers and one output back to a register; memory on the bus; the program counter to memory; instruction to decode; decode to the ALU. For `ADD A, B` the arrows go from `A` and `B` to the ALU and the result back to `A`.
2. 18 trits. Nine general registers (SP, FP, Y, X, A, B, C, D, E).
3. `1T1` (7).
4. The carries of the adder need time to settle. If the result were stored at once, an unfinished answer would be stored. The clock beat says: now it is ready.
5. `-` less, `0` equal, `+` greater.
6. The address of the next instruction.
7. It reads the first tryte of an instruction and says which operation, which registers, and what the other parts of the processor do.
8. No: it holds a pattern of 18 trits. The program decides whether that is a number, a letter or an address.
