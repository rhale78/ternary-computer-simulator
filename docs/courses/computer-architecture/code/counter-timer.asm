; Times the same piece of code as cyc-timer.asm, but with counter 0 of the chip U17 instead of MFS CYC.
; The counter counts down from RELOAD, one step per cycle; elapsed = RELOAD - COUNT.
        .equ ROUNDS, 100
        .equ CHANNEL, 117
        .equ COUNT, 118
        .equ RELOAD, 119
        .equ MODE, 121

        MOV   A, 0
        OUT   CHANNEL, A                ; counter 0
        MOV   A, 30000
        OUT   RELOAD, A
        MOV   A, 1
        OUT   MODE, A                   ; run, counting cycles
        MOV   C, ROUNDS
        MOV   A, 3
        MOV   B, 5
loop:   MUL   A, B
        DJNZ  C, loop
        IN    D, COUNT                  ; what is left
        MOV   E, 30000
        SUB   E, D                      ; cycles since the start order
        HLT
