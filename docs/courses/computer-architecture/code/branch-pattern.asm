; 1000 rounds with one forward jump (JEQ skip) whose answers follow a pattern.
; D is the value tested. Each round D = STEP - D, then the jump is taken when D = 0.
;   STEP 0, START 0: D stays 0                 -> always taken
;   STEP 1, START 0: D is 1, 0, 1, 0, ...      -> taken every second round
;   STEP 0, START 1: D is -1, 1, -1, ...       -> never taken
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
