; The same fill, ordered from the block mover U19. The program only writes orders to its ports.
        .equ TRYTES, 1000
        .equ MOVER, -9                  ; write 4: fill. Read: + while it works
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
        OUT   MOVER, A
        MOV   B, 0                      ; B counts how often we asked
wait:   ADD   B, B, 1
        IN    A, MOVER
        CMP   A, 0
        JGT   wait
        HLT
