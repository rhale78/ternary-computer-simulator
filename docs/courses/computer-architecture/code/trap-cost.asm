; ROUNDS times INT 5, with a handler that only returns. Replace INT 5 by NOP to time the rest.
        .equ ROUNDS, 100
        .equ VECTORS, 2916

        .org  VECTORS + 9 * 5           ; the slot of INT 5 (lesson 11)
        JMP   handler

        .org  3100
_start: MOV   A, VECTORS
        MTS   IVEC, A
        MOV   C, ROUNDS
loop:   INT   5
        DJNZ  C, loop
        HLT

handler: RETI
