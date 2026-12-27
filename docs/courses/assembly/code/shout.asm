; shout.asm - read a line from the keyboard, write it back in capital letters
        .equ  EXIT, 1
        .equ  READ, 14
        .equ  WRITE, 15
        .equ  KEYBOARD, 0
        .equ  SCREEN, 1

        .text
_start:
        MOV   A, READ                   ; n = read(KEYBOARD, buffer, 80)
        MOV   B, KEYBOARD
        MOV   C, buffer
        MOV   D, 80
        INT   33
        CMP   A, 0
        JLE   .done                     ; nothing came (end of input, or an error)
        MOV   E, A                      ; E = how many trytes we got
        MOV   X, buffer
        MOV   B, A                      ; B counts them down
.next:
        LDT   A, [X]
        CMP   A, 'a'
        JLT   .keep
        CMP   A, 'z'
        JGT   .keep
        SUB   A, 32                     ; 'a' is 97, 'A' is 65
        STT   [X], A
.keep:
        ADD   X, 1
        DJNZ  B, .next

        MOV   A, WRITE                  ; write(SCREEN, buffer, n)
        MOV   B, SCREEN
        MOV   C, buffer
        MOV   D, E
        INT   33
.done:
        MOV   A, EXIT
        MOV   B, 0
        INT   33

        .bss
buffer: .space 80
