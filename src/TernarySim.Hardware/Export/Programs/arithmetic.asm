; Check program 1: arithmetic, logic and flags. Every result goes to RAM from address 100 on, followed by the flags it left.
        .equ RESULTS, 100
        .equ ROM, -1594323          ; the processor starts here

        .macro KEEP reg             ; stores a register and the flags; neither changes them
        ST    [X]+, \reg
        MFS   E, FLAGS
        ST    [X]+, E
        .endm

_start: MOV   X, RESULTS
        MOV   E, ROM + 729          ; a table of trap handlers must begin at a multiple of 729
        MTS   IVEC, E

        MOV   A, 193710244          ; the greatest word
        MOV   B, 1
        ADD   A, B                  ; wraps to the smallest one, carry +
        KEEP  A
        ADC   A, A, 5               ; uses that carry, carry -
        KEEP  A
        SBB   A, A, -77
        KEEP  A
        MOV   A, -123456
        MOV   B, 789
        MUL   A, B
        KEEP  A
        MOV   A, 98765432
        MOV   B, -1234567
        MOV   C, A
        MUL   A, B                  ; too large for a word: S and C come from the high word
        KEEP  A
        MULH  C, B
        KEEP  C
        MOV   A, 100000000
        DIV   A, A, -317
        KEEP  A
        MOV   A, -100000000
        MOD   A, A, 317
        KEEP  A
        MOV   A, 5
        MOV   B, 0
        DIV   A, B                  ; traps; the handler counts it and goes on behind it
        KEEP  A
        CMP   A, 6
        SETLT D
        KEEP  D
        MOV   A, 31415926
        SHL   A, A, 4
        KEEP  A
        SHR   A, A, 7               ; rounds to the nearest number
        KEEP  A
        ROL   A, A, -5
        KEEP  A
        XOR   A, A, 27182818
        KEEP  A
        MSK   A, A, 0t1T01T01T0
        KEEP  A
        CNS   A, A, 8888
        KEEP  A
        NEG   B, A
        KEEP  B
        ABS   B, B
        KEEP  B
        SGN   B, B
        KEEP  B
        NTI   C, A
        KEEP  C
        PTI   C, A
        KEEP  C
        HLT

        .org  ROM + 729 - 18        ; vector -2: division by zero
        MFS   E, EPC
        ADD   E, E, 1               ; the length of DIV with two registers
        MTS   EPC, E
        MFS   E, CAUSE
        MTS   SCR0, E
        RETI
