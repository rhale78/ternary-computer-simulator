; bad.asm - asks the kernel for a service that does not exist (number 999)
        .text
_start:
        MOV   A, 999
        INT   33
        MOV   B, A                      ; the answer is the exit code
        MOV   A, 1
        INT   33
