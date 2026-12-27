; blit.asm - the inner loops of painting. A cell is one word: character and attribute.

; int blit(int *to, int *from, int cells)
; Copies cells and returns how many of them were different. Comparing costs no more than writing: both take one
; word over the bus. So DESK learns for nothing whether a program has changed its page.
; Two cells are loaded before the first one is used, because a loaded register is ready only one step later.

        .func blit
blit:   PUSH  X
        PUSH  Y
        LD    Y, [SP+6]
        LD    X, [SP+8]
        LD    E, [SP+10]
        MOV   D, 0
        SUB   E, 1
        JLT   .done
        JEQ   .last
.pair:  LD    A, [X]+
        LD    B, [Y]
        LD    C, [X]+
        CMP   A, B
        JEQ   .same
        ST    [Y], A
        ADD   D, 1
.same:  LD    B, [Y+2]
        ADD   Y, 4
        CMP   C, B
        JEQ   .next
        ST    [Y-2], C
        ADD   D, 1
.next:  SUB   E, 2
        JGT   .pair
        JLT   .done
.last:  LD    A, [X]
        LD    B, [Y]
        CMP   A, B
        JEQ   .done
        ST    [Y], A
        ADD   D, 1
.done:  MOV   A, D
        POP   Y
        POP   X
        RET
        .endfunc

; void blit_dark(int *to, int *from, int cells, int attr)
; Copies the characters only and gives them one attribute: what lies in a shadow.

        .func blit_dark
blit_dark:
        PUSH  X
        PUSH  Y
        LD    Y, [SP+6]
        LD    X, [SP+8]
        LD    E, [SP+10]
        LD    C, [SP+12]
        SHL   C, 9
        CMP   E, 1
        JLT   .done
.next:  LDT   A, [X]
        ADD   X, 2
        ADD   A, C
        ST    [Y]+, A
        DJNZ  E, .next
.done:  POP   Y
        POP   X
        RET
        .endfunc
