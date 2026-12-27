; Adds A[i] + B[i] for 150 words of each array, 10 passes. A starts at 2000, B at 2000 + OFFSET.
; Each array is 300 trytes, so both fit in the 729-trytes data cache, unless they land on the same places.
        .equ OFFSET, 1458
        .equ CONFIG, 121

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   D, 10
        MOV   A, 0
pass:   MOV   X, 2000
        MOV   Y, 2000 + OFFSET
        MOV   C, 150
word:   LD    B, [X]+
        ADD   A, B
        LD    B, [Y]+
        ADD   A, B
        DJNZ  C, word
        DJNZ  D, pass
        HLT
