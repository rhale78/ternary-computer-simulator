; The block mover fills 4000 trytes while the processor adds numbers in a loop of its own.
; WORK = rounds of the loop (2 instructions each). Set WORK to 1 to time the mover alone (not 0: DJNZ would then go on nearly for ever).
        .equ WORK, 1000
        .equ TRYTES, 4000
        .equ MOVER, -9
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
        OUT   MOVER, A          ; start
        MOV   C, WORK
        MOV   B, 0
work:   ADD   B, B, 3
        DJNZ  C, work
wait:   IN    A, MOVER
        CMP   A, 0
        JGT   wait
        HLT
