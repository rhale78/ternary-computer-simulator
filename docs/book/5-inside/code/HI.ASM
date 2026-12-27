; HI.ASM - the first program in assembly.
;
; Translate it with   ASM HI.ASM   and start it with   HI
;
; A program asks TernDOS for a service with INT 33. The number of the service goes into A, its arguments go
; into B, C, D and E, and the answer comes back in A. C:\LIB\SYS.H lists all services.

        .equ  EXIT, 1
        .equ  WRITE, 15
        .equ  SCREEN, 1                 ; handle 1 is where a program writes its results

        .text
_start:
        MOV   A, WRITE                  ; write(SCREEN, text, length)
        MOV   B, SCREEN
        MOV   C, text
        MOV   D, end - text             ; the assembler works out the length
        INT   33

        MOV   A, EXIT                   ; exit(0)
        MOV   B, 0
        INT   33

        .data
text:   .tryte "Hello from assembly!\n"
end:
