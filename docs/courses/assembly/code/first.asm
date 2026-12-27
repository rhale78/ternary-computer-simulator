; first.asm - registers, a sum, a difference, a number written three ways
_start:
        MOV   A, 7              ; A = 7
        MOV   B, 0t1T0          ; B = 6, written in balanced ternary
        ADD   A, B              ; A = 13
        SUB   A, 20             ; A = -7: a negative number needs no sign bit
        NEG   C, A              ; C = 7: every trit turned over
        HLT
