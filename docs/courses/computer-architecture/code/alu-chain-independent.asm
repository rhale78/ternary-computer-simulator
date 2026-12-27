; Three ADDs in a row, each on a register of its own: nothing waits for anything.
        .equ CONFIG, 121

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   C, 1000
loop:   ADD   A, A, 1
        ADD   B, B, 1
        ADD   D, D, 1
        DJNZ  C, loop
        HLT
