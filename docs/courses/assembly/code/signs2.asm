; signs2.asm - the same count as signs.asm, but with two ordinary jumps instead of BR3
_start:
        MOV   X, table
        MOV   B, (table_end - table) / 2
        MOV   A, 0
        MOV   C, 0
        MOV   D, 0
next:
        LD    E, [X]+
        TST   E
        JLT   negative                  ; first question: is it below zero?
        JGT   positive                  ; second question: is it above zero?
        ADD   C, 1                      ; neither: zero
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
