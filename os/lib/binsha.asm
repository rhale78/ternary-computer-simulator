; binsha.asm - the inner loops of SHA-256 (binsum.c). Written by hand after measuring: the same in C took ten times as long.
;
; Every number of 32 bits is kept twice, in two words each time:
;   bits    16 trits with one bit each, 0 or 1, in the trits 2 to 17 of a word. So a shift to the left drops what leaves the
;           16 bits by itself, and what a shift to the right leaves in the trits 0 and 1 is dropped at the end. Rotating is
;           two shifts and a sum, and because dropped trits are never more than a half, nothing is rounded up.
;   lanes   two bytes, one in each tryte. An ADD adds both at once, and a dozen numbers can be added before a carry
;           has to be looked at.
; Tables lead from one to the other:
;   __sha_sums    the value of 8 trits which are the sum of two bits minus 1; its middle belongs to 0
;   __sha_code    the bits of the lowest byte of a sum, __sha_low that byte, __sha_carry what goes to the next one
; Exclusive or: the trits are added modulo 3, so 1 and 1 give -1, and OR with 0 makes that 0.
;
; __sha_words: 64 times { bits low, high, lanes low, high, the constant in lanes low, high }; the first 16 are filled in.
; __sha_regs:  68 times { e: bits low, high, lanes low, high; a: the same }. The registers of SHA-256 wander from a to d and
;              from e to h, so round t finds them in the four records before its own. The first four are filled in.

        .text

        .func __sha256_rounds          ; void __sha256_rounds(void)
__sha256_rounds:

; r = x rotated to the right by n, one half: x is the half itself, y the other one. Uses t.
        .macro SHA_ROTATE r, x, y, n, t
        SHR   \r, \x, \n
        SHL   \t, \y, 16 - \n
        ADD   \r, \t
        .endm

; A = A exclusive or B
        .macro SHA_XOR
        XOR   A, B
        OR    A, A, 0
        .endm

; A holds the sum of two numbers in bits. Turns it into lanes. Uses B and C.
        .macro SHA_SUM
        SUB   A, A, 193710244           ; 1 from every trit: now they are -1 to 1 and can be cut anywhere
        SHR   B, A, 10
        SHR   A, A, 2
        SHL   C, B, 8
        SUB   A, C
        LDT   B, [B+__sha_sums+3280]
        LDT   A, [A+__sha_sums+3280]
        SHL   B, B, 9
        ADD   A, B
        .endm

; A holds lanes with large sums. Stores the bits at [p] and the lanes at [p+4], and leaves the carry in D. Uses B and C.
        .macro SHA_STORE p
        SHR   B, A, 9
        SHL   C, B, 9
        SUB   A, C                      ; A is the lower byte with its carry, B the upper one
        LDT   C, [A+__sha_carry]
        LDT   D, [A+__sha_code]
        ADD   B, C
        LDT   A, [A+__sha_low]
        LDT   C, [B+__sha_code]
        SHL   D, D, 2
        SHL   C, C, 10
        ADD   D, C
        LDT   C, [B+__sha_low]
        ST    [\p], D
        SHL   C, C, 9
        ADD   A, C
        LDT   D, [B+__sha_carry]
        ST    [\p+4], A
        .endm

        PUSH  X
        PUSH  Y
        PUSH  FP

; ---- words 16 to 63: from the words 2, 7, 15 and 16 places before ----
        MOV   Y, __sha_words+192
.word:  LD    D, [Y-180]
        LD    E, [Y-178]
        SHA_ROTATE A, D, E, 7, B        ; rotated by 7, by 18 and shifted by 3: the lower half
        SHR   B, E, 2
        SHL   C, D, 13
        SHL   C, C, 1
        ADD   B, C
        SHA_XOR
        SHA_ROTATE B, D, E, 3, C
        SHA_XOR
        MOV   FP, A
        SHA_ROTATE A, E, D, 7, B        ; the upper half
        SHR   B, D, 2
        SHL   C, E, 13
        SHL   C, C, 1
        ADD   B, C
        SHA_XOR
        SHR   B, E, 3
        SHA_XOR
        MOV   X, A
        LD    D, [Y-24]
        LD    E, [Y-22]
        SHR   A, E, 1                   ; rotated by 17, by 19 and shifted by 10
        SHL   B, D, 13
        SHL   B, B, 2
        ADD   A, B
        SHA_ROTATE B, E, D, 3, C
        SHA_XOR
        SHA_ROTATE B, D, E, 10, C
        SHA_XOR
        ADD   A, FP
        SHA_SUM
        LD    B, [Y-188]
        LD    C, [Y-80]
        ADD   A, B
        ADD   A, C
        MOV   FP, A
        SHR   A, D, 1
        SHL   B, E, 13
        SHL   B, B, 2
        ADD   A, B
        SHA_ROTATE B, D, E, 3, C
        SHA_XOR
        SHR   B, E, 10
        SHA_XOR
        ADD   A, X
        SHA_SUM
        LD    B, [Y-186]
        LD    C, [Y-78]
        ADD   A, B
        ADD   A, C
        MOV   E, A
        MOV   A, FP
        SHA_STORE Y
        ADD   E, D
        MOV   A, E
        SHA_STORE Y+2
        ADD   Y, Y, 12
        MOV   B, __sha_words+768        ; in two steps since 2027-01-02, for the shared library
        CMP   Y, B
        JNE   .word

; ---- 64 rounds ----
        MOV   Y, __sha_words
        MOV   X, __sha_regs+48
.round: LD    D, [X]                    ; e
        LD    E, [X+2]
        SHA_ROTATE A, D, E, 6, B        ; rotated by 6, 11 and 25
        SHA_ROTATE B, D, E, 11, C
        SHA_XOR
        SHA_ROTATE B, E, D, 9, C
        SHA_XOR
        LD    C, [X-16]                 ; f where e has a 1, otherwise g: g + e * (f - g)
        LD    B, [X-32]
        SUB   C, B
        MSK   C, D
        ADD   A, B
        ADD   A, C
        SHA_SUM
        LD    B, [X-44]                 ; h
        LD    C, [Y+4]
        ADD   A, B
        LD    B, [Y+8]
        ADD   A, C
        ADD   A, B
        MOV   FP, A
        SHA_ROTATE A, E, D, 6, B        ; the upper half of the same
        SHA_ROTATE B, E, D, 11, C
        SHA_XOR
        SHA_ROTATE B, D, E, 9, C
        SHA_XOR
        LD    C, [X-14]
        LD    B, [X-30]
        SUB   C, B
        MSK   C, E
        ADD   A, B
        ADD   A, C
        SHA_SUM
        LD    B, [X-42]
        LD    C, [Y+6]
        ADD   A, B
        LD    B, [Y+10]
        ADD   A, C
        ADD   A, B
        MOV   E, A
        LD    A, [X-36]                 ; the new e is that and d
        ADD   A, FP
        SHA_STORE X+16
        LD    A, [X-34]
        ST    [X+30], E                 ; for later
        ADD   A, E
        ADD   A, D
        SHA_STORE X+18
        LD    D, [X+8]                  ; a
        LD    E, [X+10]
        SHR   A, D, 2                   ; rotated by 2, 13 and 22
        SHL   B, E, 13
        SHL   B, B, 1
        ADD   A, B
        SHA_ROTATE B, D, E, 13, C
        SHA_XOR
        SHA_ROTATE B, E, D, 6, C
        SHA_XOR
        LD    B, [X-8]                  ; what two of a, b and c have: a and b, or c where a and b differ
        MOV   C, D
        AND   C, B
        ADD   A, C
        XOR   B, D
        LD    C, [X-24]
        OR    B, B, 0
        MSK   C, B
        ADD   A, C
        SHA_SUM
        ADD   FP, A
        SHR   A, E, 2
        SHL   B, D, 13
        SHL   B, B, 1
        ADD   A, B
        SHA_ROTATE B, E, D, 13, C
        SHA_XOR
        SHA_ROTATE B, D, E, 6, C
        SHA_XOR
        LD    B, [X-6]
        MOV   C, E
        AND   C, B
        ADD   A, C
        XOR   B, E
        LD    C, [X-22]
        OR    B, B, 0
        MSK   C, B
        ADD   A, C
        SHA_SUM
        LD    E, [X+30]
        ADD   E, A
        MOV   A, FP
        SHA_STORE X+24
        ADD   E, D
        MOV   A, E
        SHA_STORE X+26
        ADD   X, X, 16
        ADD   Y, Y, 12
        MOV   B, __sha_words+768
        CMP   Y, B
        JNE   .round
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc
