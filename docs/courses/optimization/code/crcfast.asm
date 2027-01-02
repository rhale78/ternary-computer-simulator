; crcfast.asm - the loop of level 5 in crc.c. Two things the compiler does not do by itself:
;   * the slot after each load has something useful in it
;   * the loop counts with DJNZ, and the sum stays in two registers that nobody else needs

        .text

        .func crc_fast                  ; void crc_fast(int *low_and_high, const char *bytes, int count)
crc_fast:
        PUSH  X
        PUSH  Y
        PUSH  FP
        LD    FP, [SP+8]                ; low_and_high
        LD    X, [SP+10]                ; bytes
        LD    Y, [SP+12]                ; count
        LD    A, [FP]                   ; the lower half
        LD    B, [FP+2]                 ; the upper half
.next:  LDT   C, [X]+
        SHL   D, B, 10                  ; the lower 8 bits of B, on their way to the upper 8 places of A
        ADD   C, C
        SHR   D, D, 2
        LD    C, [C+crc_coded]
        SHR   B, B, 8
        XOR   A, C
        OR    A, A, 0
        SHR   E, A, 8                   ; what stays
        SHL   C, E, 8
        SUB   A, C                      ; what leaves, 8 trits: the place in the table
        ADD   E, D
        SHL   A, A, 9                   ; times 4, as times 3 and once
        SHR   A, A, 9
        MOV   D, A
        SHL   A, A, 1
        ADD   D, A
        LD    A, [D+crc_table]
        LD    C, [D+crc_table+2]
        XOR   A, E
        XOR   B, C
        OR    A, A, 0
        OR    B, B, 0
        DJNZ  Y, .next
        ST    [FP], A
        ST    [FP+2], B
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc
