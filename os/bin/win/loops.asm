; loops.asm - the inner loops of WIN. A word holds six pixels of three trits each, a row of the picture is 216 trytes.
; MSK multiplies trit by trit: where the mask has a 1 the trit stays, where it has a 0 it becomes 0.

        .text

; void win_strip(int *screen, const int *colours, const int *masks, int rows, int keep)
; Six columns of a picture. Only pixels that are in the mask and in keep change.

        .func win_strip
win_strip:
        PUSH  X
        PUSH  Y
        PUSH  FP
        LD    D, [SP+8]
        LD    B, [SP+10]
        LD    X, [SP+12]
        LD    FP, [SP+14]
        LD    Y, [SP+16]
.row:   LD    A, [X]+
        MSK   A, Y
        JEQ   .next
        LD    C, [D]
        MOV   E, A
        MSK   E, C                    ; the old pixels in these places ...
        SUB   C, E                    ; ... go
        LD    E, [B]
        MSK   E, A
        ADD   C, E
        ST    [D], C
.next:  ADD   B, B, 2
        ADD   D, D, 216
        DJNZ  FP, .row
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

; void win_cell(int *screen, const int *mask, int ink, int paper, int rows)
; One letter of the terminal. ink and paper are colours in all six pixels.

        .func win_cell
win_cell:
        PUSH  X
        PUSH  Y
        LD    D, [SP+6]
        LD    B, [SP+8]
        LD    X, [SP+10]
        LD    Y, [SP+12]
        LD    E, [SP+14]
.row:   LD    A, [B]+
        MOV   C, X
        MSK   C, A
        MSK   A, Y
        SUB   C, A
        ADD   C, Y                    ; paper, without the letter, and the letter
        ST    [D], C
        ADD   D, D, 216
        DJNZ  E, .row
        POP   Y
        POP   X
        RET
        .endfunc

; void win_turn(char *screen, int trytes, int step)
; Adds step (1 or -1) to every trit without carry: minus becomes zero, zero plus, plus minus. No colour stays the same,
; and the step back brings the old picture again. On a binary machine XOR does this.

        .func win_turn
win_turn:
        LD    D, [SP+2]
        LD    E, [SP+4]
        LD    B, [SP+6]
        MUL   B, B, 9841              ; the step in all nine trits
.next:  LDT   A, [D]
        XOR   A, B
        STT   [D]+, A
        DJNZ  E, .next
        RET
        .endfunc

; int win_run(const char *from, int value, int count)
; How many trytes from here on have this value: for filling a shape in the paint program.

        .func win_run
win_run:
        LD    D, [SP+2]
        LD    B, [SP+4]
        LD    E, [SP+6]
        MOV   A, 0
        CMP   E, 0
        JLE   .end
.next:  LDT   C, [D]+
        CMP   C, B
        JNE   .end
        ADD   A, A, 1
        DJNZ  E, .next
.end:   RET
        .endfunc
