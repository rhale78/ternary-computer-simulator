; UPPER.ASM - turn a text into capital letters and put it on the screen (a bare program)
        .equ SCREEN, 1594323            ; upper left corner of the text screen
        .equ WHITE, 13 + 27 * -13       ; white letters on black

_start:
        MOV   X, text                   ; X walks over the text
        MOV   Y, SCREEN + 2 * (80 * 3 + 10)   ; line 3, column 10
.next:
        LDT   A, [X]+                   ; one character; X moves on by one tryte
        CMP   A, 0
        JEQ   .done                     ; a 0 ends the text
        CMP   A, 'a'
        JLT   .put
        CMP   A, 'z'
        JGT   .put
        SUB   A, 32                     ; 'a' is 97 and 'A' is 65
.put:
        STT   [Y], A
        ADD   Y, 2                      ; a place on the screen is two trytes
        JMP   .next
.done:
        HLT

text:   .asciz "balanced ternary needs no sign bit"
