; mypid.asm - ask the system for the number of this process (GETPID), and give it back as the exit code
        .equ  EXIT, 1
        .equ  GETPID, 4
        .text
_start:
        MOV   A, GETPID
        INT   33                        ; the answer comes back in A
        MOV   B, A                      ; exit code = the process number
        MOV   A, EXIT
        INT   33
