; Writes a greeting on the screen
; Without a system there is nobody to print for you. Each place of the screen is
; two trytes of video memory: the character, then its colours.
        .equ SCREEN, 1594323            ; the upper left corner after a reset
        .equ WHITE,  13 + 27 * -13      ; white letters on black
        .equ CELLS,  80 * 25

_start:
        MOV   X, SCREEN                 ; blanks everywhere
        MOV   A, ' ' + 19683 * WHITE    ; both trytes of a place in one word
        MOV   B, CELLS
clear:
        ST    [X]+, A
        DJNZ  B, clear

        MOV   X, greeting
        MOV   Y, SCREEN + 2 * (80 * 12 + 27)    ; line 12, column 27
letter:
        LDT   A, [X]+
        CMP   A, 0                      ; a 0 ends the text
        JEQ   done
        STT   [Y], A                    ; only the character, the colours stay
        ADD   Y, 2
        JMP   letter
done:
        HLT

greeting:
        .asciz "Hello from a bare machine!"
