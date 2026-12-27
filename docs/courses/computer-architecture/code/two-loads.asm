; Two loads in every round, from two addresses GAP trytes apart.
; Try GAP = 6, 100, 731, 1000 and 729 and compare the cycles.
        .equ GAP, 729

        MOV   X, 2000
        MOV   Y, 2000 + GAP
        MOV   C, 1000
loop:   LD    A, [X]
        LD    B, [Y]
        DJNZ  C, loop
        HLT
