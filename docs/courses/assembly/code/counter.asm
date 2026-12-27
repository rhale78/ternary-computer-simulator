; counter.asm - a program without an operating system: the timer ticks, the screen shows the count
        .equ SCREEN, 1594323            ; the upper left corner of the text screen
        .equ ROW,    80 * 2             ; trytes in one line of the screen
        .equ PERIOD, 50000              ; cycles between two ticks: 100 ticks a second at 5 MHz
        .equ PENDING, 9
        .equ ENABLE, 10
        .equ RELOAD, 19
        .equ CONTROL, 20
        .equ VECTORS, 1458              ; a multiple of 729
        .equ WHITE,  13 + 27 * -13      ; white letters on black

_start:
        MOV   X, SCREEN                 ; blank the whole screen first
        MOV   A, ' ' + 19683 * WHITE
        MOV   B, 80 * 25
clear:
        ST    [X]+, A
        DJNZ  B, clear
        MOV   A, VECTORS
        MTS   IVEC, A
        MOV   A, 1
        OUT   ENABLE, A                 ; the timer (line 0) may interrupt
        MOV   B, PERIOD
        OUT   RELOAD, B
        OUT   CONTROL, A                ; the timer runs
        EI
main:
        HLT                             ; sleep until a tick comes
        LD    A, [ticks]
        MOV   Y, SCREEN + ROW * 5 + 2 * 20 + 2 * 5     ; last digit of the number: line 5, column 25
        MOV   C, 6                      ; six digits
digit:
        MOV   B, A
        MOD   B, 10                     ; B = the last decimal digit
        ADD   B, '0'
        STT   [Y], B
        SUB   Y, 2
        DIV   A, 10
        DJNZ  C, digit
        JMP   main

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
