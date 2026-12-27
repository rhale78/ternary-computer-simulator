; ticks.asm - the timer interrupts five times; the handler counts, the main program sleeps
        .equ PERIOD, 1000               ; clock cycles between two ticks
        .equ PENDING, 9                 ; interrupt controller
        .equ ENABLE, 10
        .equ RELOAD, 19                 ; timer
        .equ CONTROL, 20
        .equ VECTORS, 1458              ; a multiple of 729

_start:
        MOV   A, VECTORS
        MTS   IVEC, A
        MOV   A, 0
        ST    [ticks], A
        MOV   A, 1
        OUT   ENABLE, A                 ; line 0 (the timer) may interrupt
        MOV   B, PERIOD
        OUT   RELOAD, B
        OUT   CONTROL, A                ; the timer runs
        EI
wait:
        HLT                             ; sleep until the next interrupt
        LD    C, [ticks]
        CMP   C, 5
        JLT   wait
        DI
        HLT

tick:
        PUSH  A
        LD    A, [ticks]
        ADD   A, 1
        ST    [ticks], A
        MOV   A, 1
        OUT   PENDING, A                ; line 0 is dealt with
        POP   A
        RETI

ticks:  .word 0

        .org  VECTORS - 90              ; line 0 is vector -10, nine trytes each
        JMP   tick
