; Mystery C. Which switch of the machine matters most for this program? Leave one out at a time.
        .equ CONFIG, 121
        .equ GAP, 729

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   X, 2000
        MOV   Y, 2000 + GAP
        MOV   C, 1000
loop:   LD    A, [X]
        LD    B, [Y]
        DJNZ  C, loop
        HLT
