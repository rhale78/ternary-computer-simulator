; Mystery B. Which switch of the machine matters most for this program? Leave one out at a time.
        .equ CONFIG, 121
        .equ STEP, 1
        .equ START, 0

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   C, 1000
        MOV   D, START
loop:   MOV   B, STEP
        SUB   B, D
        MOV   D, B
        CMP   D, 0
        JEQ   skip
        NOP
skip:   DJNZ  C, loop
        HLT
