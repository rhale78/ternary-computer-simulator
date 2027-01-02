; One number in both worlds. The chip U27 turns a ternary number into 32 bits and shows them, each bit in one trit.
        .equ N, 25                      ; try others: 1, 2, 3, 100, -1
        .equ STATUS, 135
        .equ NUMBER, 136
        .equ LOW, 133
        .equ UPPER, 132

        MOV   A, N
        OUT   NUMBER, A                 ; the chip begins at once: 18 steps, one for each trit
        CALL  wait
        IN    B, LOW                    ; bits 0 to 15
        IN    C, UPPER                  ; bits 16 to 31
        MOV   A, -2                     ; and back: 32 steps, one for each bit
        OUT   STATUS, A
        CALL  wait
        IN    D, NUMBER
        MOV   A, N
        HLT

wait:   IN    E, STATUS
        TST   E
        JGT   wait
        RET
