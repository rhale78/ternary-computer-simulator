; signs.asm - count the negative, zero and positive numbers of a table
; A counts the negative, C the zero and D the positive ones. B counts the table down. X walks through it.
_start:
        MOV   X, table
        MOV   B, (table_end - table) / 2
        MOV   A, 0
        MOV   C, 0
        MOV   D, 0
next:
        LD    E, [X]+
        TST   E                         ; S becomes -, 0 or +
        BR3   negative, positive        ; one instruction, three ways: 0 falls through
        ADD   C, 1
        JMP   again
negative:
        ADD   A, 1
        JMP   again
positive:
        ADD   D, 1
again:
        DJNZ  B, next
        HLT

table:  .word 5, -3, 0, 12, -7, 0, 0, 9, -1, -20
table_end:
