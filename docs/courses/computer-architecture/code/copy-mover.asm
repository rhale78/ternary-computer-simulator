; Fills 1000 trytes with 7 (mover order 4), then copies them 10000 trytes up (order 1),
; and reads the result back with the processor. D must be 7 at the end.
        .equ TRYTES, 1000
        .equ MOVER, -9
        .equ FROM, -8
        .equ TO, -7
        .equ COUNT, -6
        .equ VALUE, -10

        MOV   A, 7
        OUT   VALUE, A
        MOV   A, 20000
        OUT   TO, A
        MOV   A, TRYTES
        OUT   COUNT, A
        MOV   A, 4
        OUT   MOVER, A                  ; fill
w1:     IN    A, MOVER
        CMP   A, 0
        JGT   w1

        MOV   A, 20000
        OUT   FROM, A
        MOV   A, 30000
        OUT   TO, A
        MOV   A, TRYTES
        OUT   COUNT, A
        MOV   A, 1
        OUT   MOVER, A                  ; copy up
w2:     IN    A, MOVER
        CMP   A, 0
        JGT   w2

        MOV   X, 30500
        LDT   D, [X]                    ; a tryte from the middle of the copy
        HLT
