; The same product in both worlds: MUL of the processor, 18 trits, and order 7 of the chip U27, 32 bits.
        .equ FIRST, 1234
        .equ SECOND, -567
        .equ ORDER, 7                   ; 7 multiplies, 8 divides. For 8 change MUL below to DIV as well
        .equ STATUS, 135
        .equ NUMBER, 136
        .equ OTHER, 137

        MOV   A, FIRST
        MOV   B, SECOND
        MFS   X, CYC
        MUL   A, B
        MFS   Y, CYC
        SUB   Y, X                      ; Y: cycles of the processor, one of them for reading the clock
        PUSH  A

        MFS   X, CYC
        MOV   A, FIRST
        OUT   NUMBER, A
        CALL  wait
        MOV   A, SECOND
        OUT   OTHER, A
        CALL  wait
        MFS   C, CYC
        MOV   A, ORDER
        OUT   STATUS, A
        CALL  wait
        MFS   D, CYC
        SUB   D, C                      ; D: cycles of the calculation in the chip, waiting loop included
        MOV   A, -2
        OUT   STATUS, A
        CALL  wait
        IN    B, NUMBER                 ; B: its result
        MFS   C, CYC
        SUB   C, X                      ; C: the whole way, there and back
        POP   A                         ; A: the result of the processor
        HLT

wait:   IN    E, STATUS
        TST   E
        JGT   wait
        RET
