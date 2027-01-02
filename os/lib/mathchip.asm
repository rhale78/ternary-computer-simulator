; mathchip.asm - + - * / on float with the math chip U25, for programs that run where there is one.
;
; int __fadd(int a, int b)      and __fsub, __fmul, __fdiv: the compiler calls them for the operators.
;
; float.c can do the same without the chip, and trit by trit with the same result. The chip is worth it for these four:
; cycles for one operator, with the call, measured on 2026-12-26 on a board with 2 wait states:
;
;                         +     -     *     /
;     with the chip      60    61    76    97
;     float.c           147   190   152   375       (FLOATS /T under TernDOS)
;
; Comparing and changing whole numbers to floats and back stay in float.c: these functions are as short as the way to the chip.
;
; A program may not use ports, so it asks the kernel, with a trap that is made for nothing else (INT 34, see
; os/kernel/trap.asm). Interrupts are off in there: a calculation is begun, waited for and read without a break, and neither
; another program nor another thread of this one ever sees half of it. In kernel mode, where a program on the bare
; machine runs, there is nobody to ask, and the same is done here.
;
; An empty socket answers 0. Then float.c takes over, for the rest of the program.

; __math_chip (float.c) says 1: the kernel has a chip, -1: there is none, 0: not known yet. Until 2027-01-02 it was here. Only C can store into a
; variable in a program and in a shared library alike, so __math_found() does that, once in a program.

        .func __fadd
__fadd:
        MOV   C, 1
        MOV   E, __fadd_soft
        JMP   __math
        .endfunc

        .func __fsub
__fsub:
        MOV   C, -1
        MOV   E, __fsub_soft
        JMP   __math
        .endfunc

        .func __fmul
__fmul:
        MOV   C, 3
        MOV   E, __fmul_soft
        JMP   __math
        .endfunc

        .func __fdiv
__fdiv:
        MOV   C, -3
        MOV   E, __fdiv_soft
        JMP   __math
        .endfunc

        .func __math                    ; C the order, E the function of float.c that can do it as well
        .equ  MATH_ORDER, 144
        .equ  MATH_A, 145
        .equ  MATH_B, 146
        .equ  MATH_RESULT, 147
__math:
        LD    D, [__math_chip]
        LD    A, [SP+2]
        LD    B, [SP+4]
        TST   D
        JLE   .other
        INT   34                        ; A result, C status
        TST   C
        JEQ   .none
        RET
.none:  PUSH  E
        MOV   D, -1
        PUSH  D
        CALL  __math_found
        ADD   SP, 2
        POP   E
.soft:  JMP   [E]
.other: JLT   .soft
        MFS   D, FLAGS
        CMP   D, -13
        JLT   .bare
        PUSH  E
        PUSH  C
        MOV   D, 1                      ; the kernel answers in any case
        PUSH  D
        CALL  __math_found
        ADD   SP, 2
        POP   C
        POP   E
        JMP   __math
.bare:  DI
        OUT   MATH_A, A
        OUT   MATH_B, B
        OUT   MATH_ORDER, C
.wait:  IN    C, MATH_ORDER
        TST   C
        JGT   .wait
        IN    A, MATH_RESULT
        MTS   FLAGS, D
        TST   C
        JEQ   .none
        RET
        .endfunc
