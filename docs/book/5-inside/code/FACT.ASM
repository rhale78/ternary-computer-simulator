; FACT.ASM - 7! with a function that calls itself. The argument and the answer are in A.
_start:
        MOV   A, 7
        CALL  fact
        ST    [result], A
        HLT

fact:
        CMP   A, 1
        JLE   .base                     ; 1! is 1
        PUSH  A                         ; keep n on the stack
        SUB   A, 1
        CALL  fact                      ; A = (n - 1)!
        POP   B                         ; B = n
        MUL   A, B
        RET
.base:
        MOV   A, 1
        RET

result: .word 0
