; usec.asm - call the function add3 that the C compiler made: arguments pushed last first
_start:
        MOV   A, 30
        PUSH  A                         ; c
        MOV   A, 20
        PUSH  A                         ; b
        MOV   A, 10
        PUSH  A                         ; a: the first argument ends up at [SP+2]
        CALL  add3
        ADD   SP, 6                     ; the caller takes the three arguments away
        HLT
