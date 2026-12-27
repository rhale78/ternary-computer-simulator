; calls.asm - one piece of code, used from two places: CALL goes there, RET comes back
_start:
        MOV   A, 5
        CALL  triple                    ; A = 15
        MOV   B, A
        MOV   A, 4
        CALL  triple                    ; A = 12
        ADD   A, B                      ; 12 + 15
        HLT

triple:                                 ; A = A * 3: one shift left by one trit
        SHL   A, 1
        RET
