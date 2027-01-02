; numbers.asm - reading whole numbers, and the long numbers behind floats. Written by hand after measuring: atoi("12345") took 1,100
; cycles in C, and a float in a text 30,000.

        .text

; Blanks, a sign and decimal digits. Another base, 0t and its like, other white space, a number that is too large, and no number
; at all go to __strtol_rest in number.c, which begins anew.

        .func strtol                    ; int strtol(const char *s, char **end, int base)
strtol:
        LD    D, [SP+6]
        LD    B, [SP+2]
        MOV   E, 0                      ; -1 with a -
        TST   D
        JEQ   .blank
        CMP   D, 10
        JNE   .rest
.blank: LDT   C, [B]+
        CMP   C, ' '
        JEQ   .blank
        CMP   C, '-'
        JNE   .plus
        MOV   E, -1
        JMP   .sign
.plus:  CMP   C, '+'
        JNE   .first
.sign:  LDT   C, [B]+
.first: SUB   A, C, '0'
        JLT   .rest
        JGT   .begin
        LDT   C, [B]                    ; 0t, 0z or 0x?
        CMP   C, '9'
        JGT   .rest
.begin: CMP   A, 9
        JGT   .rest
.digit: LDT   C, [B]+
        SUB   C, '0'
        JLT   .end
        CMP   C, 9
        JGT   .end
        CMP   A, 19371024               ; a tenth of the largest word
        JGE   .rest
        ADD   C, A                      ; ten times is nine times and once
        SHL   A, A, 2
        ADD   A, C
        JMP   .digit
.end:   LD    D, [SP+4]
        TST   D
        JEQ   .out
        SUB   B, 1
        ST    [D], B
.out:   TST   E
        JEQ   .done
        NEG   A, A
.done:  RET
.rest:  JMP   __strtol_rest
        .endfunc

; a = a * by + carry, for a number in pieces from 0 to 6560, the lowest first; count is at least 1. Returns what runs over at the top. By 10 and by 3
; need no multiplier.

        .func __grow                    ; int __grow(int *a, int count, int by, int carry)
        .macro GROW_PIECE               ; A the piece after the multiplication, D the carry
        ADD   A, D
        SHR   D, A, 8
        SHL   E, D, 8
        SUB   A, E
        JGE   .positive
        ADD   A, 6561                   ; to the nearest, but these digits shall not be negative
        SUB   D, 1
.positive:
        ST    [B]+, A
        .endm
__grow:
        LD    B, [SP+2]
        LD    C, [SP+4]
        LD    E, [SP+6]
        LD    D, [SP+8]
        CMP   E, 10
        JEQ   .ten
        CMP   E, 3
        JEQ   .three
        PUSH  X
        MOV   X, E
.any:   LD    A, [B]
        MUL   A, X
        GROW_PIECE
        DJNZ  C, .any
        POP   X
        MOV   A, D
        RET
.ten:   LD    A, [B]
        SHL   E, A, 2
        ADD   A, E
        GROW_PIECE
        DJNZ  C, .ten
        MOV   A, D
        RET
.three: LD    A, [B]
        SHL   A, A, 1
        GROW_PIECE
        DJNZ  C, .three
        MOV   A, D
        RET
        .endfunc
