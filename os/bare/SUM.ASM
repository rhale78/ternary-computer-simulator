; Adds up a table
; X walks through the table, one word (two trytes) at a time. B counts down.
_start:
        MOV  X, table
        MOV  B, (table_end - table) / 2
        MOV  A, 0
next:
        LD   C, [X]+
        ADD  A, C
        DJNZ B, next
        ST   [sum], A
        HLT

table:  .word 3, 14, 15, -9, 26, 5, -35, 8, 9, 7
table_end:
sum:    .word 0
