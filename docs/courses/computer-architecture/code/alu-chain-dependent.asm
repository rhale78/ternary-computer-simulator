; Three ADDs in a row, each needs the result of the one before. Try CONFIG 121 and 118 (forwarding off).
        .equ CONFIG, 121

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   C, 1000
loop:   ADD   A, A, 1
        ADD   A, A, 1
        ADD   A, A, 1
        DJNZ  C, loop
        HLT
