; The same sort with two conditional jumps instead of BR3. Compare with three-way-br3.asm.
        MOV   C, 1000
        MOV   A, -500
        MOV   B, 0
        MOV   D, 0
        MOV   E, 0
loop:   CMP   A, 0
        JLT   neg
        JGT   pos
        ADD   D, D, 1
        JMP   next
neg:    ADD   B, B, 1
        JMP   next
pos:    ADD   E, E, 1
next:   ADD   A, A, 1
        DJNZ  C, loop
        HLT
