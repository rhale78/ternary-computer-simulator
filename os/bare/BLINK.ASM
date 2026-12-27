; Lets pin 0 of the header J10 blink
; The timer interrupts the processor, and the program brings its own handler.
; Pin 0 changes between + and -, once in each PERIOD.
        .equ PERIOD, 500000             ; clock cycles: a tenth of a second at 5 MHz
        .equ PINS, 0                    ; ports of the pins
        .equ DIRECTION, 1
        .equ PENDING, 9                 ; ports of the interrupt controller
        .equ ENABLE, 10
        .equ RELOAD, 19                 ; ports of the timer
        .equ CONTROL, 20
        .equ VECTORS, 1458              ; must be a multiple of 729

_start:
        MOV   A, VECTORS
        MTS   IVEC, A                   ; here the processor looks for handlers
        MOV   A, 1
        OUT   DIRECTION, A              ; pin 0 is an output
        OUT   ENABLE, A                 ; the timer is line 0 and may interrupt
        MOV   D, 1                      ; the next level of the pin
        MOV   B, PERIOD
        OUT   RELOAD, B
        OUT   CONTROL, A                ; the timer runs
        EI
wait:
        HLT                             ; sleep until the next interrupt
        JMP   wait

tick:
        OUT   PINS, D
        NEG   D, D                      ; + becomes -, - becomes +
        OUT   PENDING, A                ; A is still 1: line 0 is dealt with
        RETI

        .org  VECTORS - 90              ; line 0 has vector -10, nine trytes each
        JMP   tick
