/* disasm.h - from trytes back to assembly. */
#ifndef DISASM_H
#define DISASM_H

/* Writes the instruction at `address` as text and returns its length in trytes. Relative jumps are shown with
   the address they lead to. */
int disassemble(int address, char *text);

#endif
