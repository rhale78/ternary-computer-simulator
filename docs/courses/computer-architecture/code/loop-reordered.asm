; The same work with the NOP between the load and the instruction that uses its result.
        .equ CONFIG, 121

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   X, 2000
        MOV   A, 0
        MOV   C, 1000
loop:   LD    B, [X]
        NOP
        ADD   A, B
        DJNZ  C, loop
        HLT
