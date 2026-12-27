; Sorts the numbers -500 .. 499 into negative, zero and positive with BR3. Compare with three-way-jumps.asm.
        MOV   C, 1000
        MOV   A, -500
        MOV   B, 0
        MOV   D, 0
        MOV   E, 0
loop:   CMP   A, 0
        BR3   neg, pos
        ADD   D, D, 1
        JMP   next
neg:    ADD   B, B, 1
        JMP   next
pos:    ADD   E, E, 1
next:   ADD   A, A, 1
        DJNZ  C, loop
        HLT
