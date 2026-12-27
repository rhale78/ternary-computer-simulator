; Mystery A. Which switch of the machine matters most for this program? Leave one out at a time.
        .equ CONFIG, 121

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   X, 2000
        MOV   A, 0
        MOV   C, 1000
loop:   LD    B, [X]
        ADD   A, B
        NOP
        DJNZ  C, loop
        HLT
