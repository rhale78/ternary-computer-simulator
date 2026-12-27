; table.asm - look a value up in a table by its number: the day of the week has a name of three letters
; X points at the table, B is the index (0 to 6); each entry is 4 trytes: three letters and a 0
_start:
        MOV   B, 3                      ; day number 3
        MUL   B, 4                      ; 4 trytes in an entry
        MOV   X, days
        ADD   X, B                      ; X = days + 3 * 4
        LDT   A, [X]                    ; first letter
        LDT   C, [X+1]                  ; second letter
        LDT   D, [X+2]                  ; third letter
        HLT

days:   .asciz "Mon"
        .asciz "Tue"
        .asciz "Wed"
        .asciz "Thu"
        .asciz "Fri"
        .asciz "Sat"
        .asciz "Sun"
