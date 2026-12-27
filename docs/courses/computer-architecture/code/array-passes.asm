; Adds an array of WORDS words, PASSES times. Compare CFG 121 with CFG 40 (data cache off).
; The array takes 2 * WORDS trytes. The data cache holds 729 trytes.
        .equ CONFIG, 121
        .equ WORDS, 300
        .equ PASSES, 10

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   D, PASSES
        MOV   A, 0
pass:   MOV   X, 4000
        MOV   C, WORDS
word:   LD    B, [X]+
        ADD   A, B
        DJNZ  C, word
        DJNZ  D, pass
        HLT
