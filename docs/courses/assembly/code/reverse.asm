; reverse.asm - turn a table of five words round, in place, with two pointers
_start:
        MOV   X, table                  ; X at the first word
        MOV   Y, table_end - 2          ; Y at the last word
swap:
        CMP   X, Y
        JGE   done                      ; the pointers have met
        LD    A, [X]
        LD    B, [Y]
        ST    [X], B
        ST    [Y], A
        ADD   X, 2
        SUB   Y, 2
        JMP   swap
done:
        MOV   X, table                  ; look at the result: five loads, one for each of A to E
        LD    A, [X]
        LD    B, [X+2]
        LD    C, [X+4]
        LD    D, [X+6]
        LD    E, [X+8]
        HLT

table:  .word 1, 2, 3, 4, 5
table_end:
