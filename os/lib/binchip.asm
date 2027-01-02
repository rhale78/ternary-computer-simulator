; binchip.asm - the way to the binary coprocessor U27, for programs under TernDOS.
;
; A program may not use ports, so it asks the kernel, with a trap that is made for nothing else (INT 35, see os/kernel/trap.asm). Interrupts are off
; in there, so no other program comes between the numbers and the result.
;
; On the bare machine there is nobody to ask. These functions answer 0 or less than 0 then, and the C functions calculate by themselves.

        .text

        .func u32_order               ; int u32_order(int *r, const int *a, const int *b, int order, int *upper)
u32_order:                            ; the status, or 0: nothing was done. upper: the upper half of a product, or a rest; or NULL
        MFS   A, FLAGS
        CMP   A, -13
        JLT   .none
        PUSH  X
        LD    X, [SP+6]                 ; a
        LD    A, [X]
        LD    B, [X+2]
        LD    X, [SP+8]                 ; b, or NULL for an order that does not need it
        LD    C, [SP+10]
        CMP   C, 13                     ; more would be an order for whole numbers
        JGT   .wrong
        TST   X
        JEQ   .alone
        LD    D, [X]
        LD    E, [X+2]
.alone:
        INT   35
        TST   C
        JEQ   .wrong
        LD    X, [SP+4]                 ; r
        ST    [X], A
        ST    [X+2], B
        LD    X, [SP+12]
        MOV   A, C
        TST   X
        JEQ   .out
        ST    [X], D
        ST    [X+2], E
.out:   POP   X
        RET
.wrong: MOV   A, 0
        POP   X
        RET
.none:  MOV   A, 0
        RET
        .endfunc

        .func int_order                 ; int int_order(int *a, int b, int order): a = a order b. The status, or 0
int_order:
        MFS   A, FLAGS
        CMP   A, -13
        JLT   .none
        LD    C, [SP+6]
        LD    D, [SP+2]
        CMP   C, 1                      ; less than that would be an order for halves
        JLT   .none
        LD    B, [SP+4]
        ADD   C, C, 27                  ; whole numbers, not halves
        LD    A, [D]
        INT   35
        TST   C
        JEQ   .none
        ST    [D], A
        MOV   A, C
        RET
.none:  MOV   A, 0
        RET
        .endfunc

        .func __checksum                ; int __checksum(int *sum, const char *bytes, int count): 1, 0 when something is no byte, or less than 0
__checksum:
        MFS   A, FLAGS
        CMP   A, -13
        JLT   .none
        LD    B, [SP+2]
        LD    C, [SP+4]
        LD    D, [SP+6]
        MOV   A, 115                    ; SYS_CHECKSUM
        INT   33
        RET
.none:  MOV   A, -1
        RET
        .endfunc
