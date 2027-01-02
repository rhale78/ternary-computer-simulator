/* step.h - for the tests that run single instructions: cpu.c and map.c. */
#ifndef STEP_H
#define STEP_H

#include "diag.h"

#define FORM_R -1                          /* registers only; then with a tryte behind it, and with a word */
#define FORM_I 0
#define FORM_L 1

#define NOP_CODE -6480
#define QUIET    (FLAG_KERNEL - FLAG_I)    /* kernel mode, no interrupts */

enum { HLT = 2, INT = 3, RETI = 4, SEI = -1, MTS = -3, MOV = 5, CMP = 10, SET = 27, DIV = 25, MOD = 26, MULW = 33, DIVM = 35,
       JMP = -5, CALL = -6, RET = -7, BR3 = -8, DJNZ = -9, LD = -14, ST = -15, LDT = -16, STT = -17, LDA = -18, STA = -19,
       LDTA = -20, STTA = -21, SWP = -22, LDP = -23, STP = -24, LDM = -25, STM = -26, LDTP = -27, STTP = -28, LDTM = -29, STTM = -30,
       IN = -32, OUT = -33 };

extern int want[REGISTERS];                /* what the registers must hold afterwards */

void put(int form, int op, int rd, int rs, int immediate);         /* the instruction. Registers as in step_in: SP ... E */
void prepare(void);                        /* a number of its own for every register, kernel mode, no interrupts */
void go(void);
void expect_all(void);                     /* want: nothing changes */
int  is_right(const char *name, int path); /* 1 when the step went where it should and all registers are right */
int  same_flags(const char *name, int flags);
void must_trap(const char *name, int cause, int length);           /* goes, too. length: from the instruction to EPC */

#endif
