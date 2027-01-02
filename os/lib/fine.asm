; fine.asm - the inner loops of fine graphics (graph.c). A word holds six pixels of three trits, the leftmost one lowest.
;
; graph.c cuts everything to the screen, works out words and masks once per call and leaves them in __gr_job, in words:
;    0 to        address of the word with the first pixel     14 first      mask of the first word: 1 in the trits that change
;    2 from      the same in the source                       16            the other trits of the first word
;    4 to step   from row to row                              18 last       mask of the last word (of the only one, when
;    6 from step                                              20            there is just one), and its other trits
;    8 rows                                                   22 more       the last word needs one more word of the source
;   10 fours     whole words between them, four at a time;    24 late       the source begins one tryte later than a word does
;                -1 when there is only one word
;   12 ones      and the rest of them
; __gr_strip has from: mask, fours: colour in six pixels, ones: place 0 to 2 of its first pixel in the tryte, first: pixels.
; MSK multiplies trit by trit: a mask trit of 1 keeps, 0 clears.

        .text

        .func __gr_fill                ; void __gr_fill(void)     [2] is the colour in all six pixels, [14] and [18]
__gr_fill:                              ;                          are the colour cut to the first and to the last word
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   X, __gr_job
        LD    FP, [X]
        LD    Y, [X+2]
        LD    B, [X+8]
.row:   MOV   D, FP
        ADD   FP, FP, 216
        LD    E, [X+10]
        TST   E
        JLT   .last
        LD    A, [D]
        LD    C, [X+16]
        MSK   A, C
        LD    C, [X+14]
        ADD   A, C
        ST    [D]+, A
        TST   E
        JEQ   .rest
.four:  ST    [D]+, Y
        ST    [D]+, Y
        ST    [D]+, Y
        ST    [D]+, Y
        DJNZ  E, .four
.rest:  LD    E, [X+12]
        TST   E
        JEQ   .last
.one:   ST    [D]+, Y
        DJNZ  E, .one
.last:  LD    A, [D]
        LD    C, [X+20]
        MSK   A, C
        LD    C, [X+18]
        ADD   A, C
        ST    [D], A
        DJNZ  B, .row
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

; --- copying rows: __gr_copy0 when the pixels stand at the same places in their trytes, the others when they have to
; move one or two places to the left on the way. Moving to the right is the same with the source a tryte earlier. -------

        .func __gr_copy0               ; void __gr_copy0(void)
__gr_copy0:
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   X, __gr_job
.row:   LD    D, [X]
        LD    B, [X+2]
        LD    E, [X+4]
        ADD   E, D
        ST    [X], E
        LD    E, [X+6]
        ADD   E, B
        ST    [X+2], E
        LD    E, [X+10]
        TST   E
        JLT   .last                   ; one word is all
        LD    A, [B]+
        LD    C, [X+14]
        MSK   A, C
        LD    C, [X+16]
        LD    FP, [D]
        MSK   C, FP
        ADD   A, C
        ST    [D]+, A
        TST   E
        JEQ   .rest
.four:  LD    A, [B]+
        ST    [D]+, A
        LD    A, [B]+
        ST    [D]+, A
        LD    A, [B]+
        ST    [D]+, A
        LD    A, [B]+
        ST    [D]+, A
        DJNZ  E, .four
.rest:  LD    E, [X+12]
        TST   E
        JEQ   .last
.one:   LD    A, [B]+
        ST    [D]+, A
        DJNZ  E, .one
.last:  LD    C, [X+18]
        CMP   C, 9841                 ; only pixels of the low tryte: the one behind it may belong to somebody else
        JGT   .whole
        LDT   A, [B]
        MSK   A, C
        LD    C, [X+20]
        LDT   FP, [D]
        MSK   C, FP
        ADD   A, C
        STT   [D], A
        JMP   .next
.whole: LD    A, [B]
        MSK   A, C
        LD    C, [X+20]
        LD    FP, [D]
        MSK   C, FP
        ADD   A, C
        ST    [D], A
.next:  LD    E, [X+8]
        SUB   E, E, 1
        ST    [X+8], E
        JNE   .row
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

        .func __gr_copy1               ; void __gr_copy1(void)
__gr_copy1:
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   X, __gr_job
.row:   LD    D, [X]
        LD    B, [X+2]
        LD    E, [X+4]
        ADD   E, D
        ST    [X], E
        LD    E, [X+6]
        ADD   E, B
        ST    [X+2], E
        LD    A, [X+24]
        LD    Y, [B]                  ; the row begins in this word, or in its high tryte ...
        ADD   B, B, 2
        TST   A
        JEQ   .in
        SHL   Y, Y, 9                 ; ... with nothing of interest before it
        SUB   B, B, 1
.in:    SHR   Y, Y, 3                 ; Y: what the last word leaves for the next one
        LD    E, [X+10]
        TST   E
        JLT   .last                   ; one word is all
        LD    A, [B]+
        ROL   C, A, -3                ; the first pixel of the next word goes to the last place
        MSK   C, C, 186535791
        ADD   Y, C
        LD    C, [X+14]
        MSK   Y, C
        LD    C, [X+16]
        LD    FP, [D]
        MSK   C, FP
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 3
        TST   E
        JEQ   .rest
.four:  LD    A, [B]+
        ROL   C, A, -3                ; the first pixel of the next word goes to the last place
        MSK   C, C, 186535791
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 3
        LD    A, [B]+
        ROL   C, A, -3                ; the first pixel of the next word goes to the last place
        MSK   C, C, 186535791
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 3
        LD    A, [B]+
        ROL   C, A, -3                ; the first pixel of the next word goes to the last place
        MSK   C, C, 186535791
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 3
        LD    A, [B]+
        ROL   C, A, -3                ; the first pixel of the next word goes to the last place
        MSK   C, C, 186535791
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 3
        DJNZ  E, .four
.rest:  LD    E, [X+12]
        TST   E
        JEQ   .last
.one:   LD    A, [B]+
        ROL   C, A, -3                ; the first pixel of the next word goes to the last place
        MSK   C, C, 186535791
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 3
        DJNZ  E, .one
.last:  LD    A, [X+22]
        TST   A
        JEQ   .end                    ; the row of the source is used up
        LDT   A, [B]                  ; its next one or two pixels are in the low tryte
        ROL   C, A, -3                ; the first pixel of the next word goes to the last place
        MSK   C, C, 186535791
        ADD   Y, C
.end:   LD    C, [X+18]
        MSK   Y, C
        CMP   C, 9841                 ; as in __gr_copy0
        JGT   .whole
        LD    C, [X+20]
        LDT   FP, [D]
        MSK   C, FP
        ADD   Y, C
        STT   [D], Y
        JMP   .next
.whole: LD    C, [X+20]
        LD    FP, [D]
        MSK   C, FP
        ADD   Y, C
        ST    [D], Y
.next:  LD    E, [X+8]
        SUB   E, E, 1
        ST    [X+8], E
        JNE   .row
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

        .func __gr_copy2               ; void __gr_copy2(void)
__gr_copy2:
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   X, __gr_job
.row:   LD    D, [X]
        LD    B, [X+2]
        LD    E, [X+4]
        ADD   E, D
        ST    [X], E
        LD    E, [X+6]
        ADD   E, B
        ST    [X+2], E
        LD    A, [X+24]
        LD    Y, [B]                  ; the row begins in this word, or in its high tryte ...
        ADD   B, B, 2
        TST   A
        JEQ   .in
        SHL   Y, Y, 9                 ; ... with nothing of interest before it
        SUB   B, B, 1
.in:    SHR   Y, Y, 6                 ; Y: what the last word leaves for the next one
        LD    E, [X+10]
        TST   E
        JLT   .last                   ; one word is all
        LD    A, [B]+
        SHL   C, A, 12                ; the first two pixels of the next word go to the last places
        ADD   Y, C
        LD    C, [X+14]
        MSK   Y, C
        LD    C, [X+16]
        LD    FP, [D]
        MSK   C, FP
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 6
        TST   E
        JEQ   .rest
.four:  LD    A, [B]+
        SHL   C, A, 12                ; the first two pixels of the next word go to the last places
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 6
        LD    A, [B]+
        SHL   C, A, 12                ; the first two pixels of the next word go to the last places
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 6
        LD    A, [B]+
        SHL   C, A, 12                ; the first two pixels of the next word go to the last places
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 6
        LD    A, [B]+
        SHL   C, A, 12                ; the first two pixels of the next word go to the last places
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 6
        DJNZ  E, .four
.rest:  LD    E, [X+12]
        TST   E
        JEQ   .last
.one:   LD    A, [B]+
        SHL   C, A, 12                ; the first two pixels of the next word go to the last places
        ADD   Y, C
        ST    [D]+, Y
        SHR   Y, A, 6
        DJNZ  E, .one
.last:  LD    A, [X+22]
        TST   A
        JEQ   .end                    ; the row of the source is used up
        LDT   A, [B]                  ; its next one or two pixels are in the low tryte
        SHL   C, A, 12                ; the first two pixels of the next word go to the last places
        ADD   Y, C
.end:   LD    C, [X+18]
        MSK   Y, C
        CMP   C, 9841                 ; as in __gr_copy0
        JGT   .whole
        LD    C, [X+20]
        LDT   FP, [D]
        MSK   C, FP
        ADD   Y, C
        STT   [D], Y
        JMP   .next
.whole: LD    C, [X+20]
        LD    FP, [D]
        MSK   C, FP
        ADD   Y, C
        ST    [D], Y
.next:  LD    E, [X+8]
        SUB   E, E, 1
        ST    [X+8], E
        JNE   .row
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

; --- one colour through a mask, six pixels wide. B: the mask, a word of 1s and 0s per row. D: the word on the screen.
; X: the colour in all six pixels. Y: 1 in the trits that may change. FP: rows. FP, X and Y are not saved here. -----------

        .func __gr_rows0
__gr_rows0:
.row:   LD    A, [B]+
        MSK   A, Y                    ; the pixels that belong to this word
        JEQ   .next
        LD    C, [D]
        MOV   E, A
        MSK   E, X                    ; the new pixels
        MSK   A, C                    ; the old ones in their places
        SUB   C, A
        ADD   C, E
        ST    [D], C
.next:  ADD   D, D, 216
        DJNZ  FP, .row
        RET
        .endfunc

        .func __gr_rows1
__gr_rows1:
.row:   LD    A, [B]+
        ROL   A, A, 3
        MSK   A, Y                    ; the pixels that belong to this word
        JEQ   .next
        LD    C, [D]
        MOV   E, A
        MSK   E, X                    ; the new pixels
        MSK   A, C                    ; the old ones in their places
        SUB   C, A
        ADD   C, E
        ST    [D], C
.next:  ADD   D, D, 216
        DJNZ  FP, .row
        RET
        .endfunc

        .func __gr_rows2
__gr_rows2:
.row:   LD    A, [B]+
        ROL   A, A, 6
        MSK   A, Y                    ; the pixels that belong to this word
        JEQ   .next
        LD    C, [D]
        MOV   E, A
        MSK   E, X                    ; the new pixels
        MSK   A, C                    ; the old ones in their places
        SUB   C, A
        ADD   C, E
        ST    [D], C
.next:  ADD   D, D, 216
        DJNZ  FP, .row
        RET
        .endfunc

        .func __gr_place                ; both words that a strip can touch. A: place 0 to 2 of its first pixel
__gr_place:
        CMP   A, 1
        JLT.L __gr_rows0
        JGT   .two
        SHR   A, Y, 13                  ; the pixels beyond this word; one shift goes only 13 far
        SHR   A, A, 2
        SHL   Y, Y, 3
        TST   A
        JEQ.L __gr_rows1
        PUSH  A
        PUSH  B
        PUSH  D
        PUSH  FP
        CALL  __gr_rows1
        POP   FP
        POP   D
        POP   B
        POP   Y
        ADD   D, D, 2
        JMP.L __gr_rows1
.two:   SHR   A, Y, 12
        SHL   Y, Y, 6
        TST   A
        JEQ.L __gr_rows2
        PUSH  A
        PUSH  B
        PUSH  D
        PUSH  FP
        CALL  __gr_rows2
        POP   FP
        POP   D
        POP   B
        POP   Y
        ADD   D, D, 2
        JMP.L __gr_rows2
        .endfunc

        .func __gr_strip                ; void __gr_strip(void): one strip, as __gr_job says
__gr_strip:
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   E, __gr_job
        LD    D, [E]
        LD    B, [E+2]
        LD    FP, [E+8]
        LD    X, [E+10]
        LD    A, [E+12]
        LD    Y, [E+14]
        CALL  __gr_place
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

; Letters of one strip, all rows of which are on the screen. In __gr_run, in words: 0 x, 2 address of the row, 4 text,
; 6 first and 8 number of characters of the font, 10 widths or 0, 12 width, 14 masks, 16 trytes per letter, 18 rows,
; 20 colour, 22 room up to the right edge, 24 what stands for characters the font does not have, 26 normal graphics. Stops at the end of the
; text or at a letter that does not fit, with x and text there.
        .func __gr_letters              ; void __gr_letters(void)
__gr_letters:
        PUSH  X
        PUSH  Y
        PUSH  FP
.letter:
        MOV   X, __gr_run
        LD    B, [X+4]
        LDT   A, [B]+
        LD    C, [X+6]
        TST   A
        JEQ   .done
        SUB   A, C
        JLT   .strange
        LD    C, [X+8]
        CMP   A, C
        JLT   .known
.strange:
        LD    A, [X+24]
.known: LD    C, [X+10]
        LD    D, [X+22]
        TST   C
        JEQ   .same
        ADD   C, A
        LDT   C, [C]
        JMP   .wide
.same:  LD    C, [X+12]
.wide:  LD    E, [X+16]
        SUB   D, C
        JLT   .done
        ST    [X+22], D
        ST    [X+4], B
        LD    B, [X+14]
        MUL   A, E
        ADD   B, A                      ; the mask of the letter
        LD    A, [X]
        MOV   E, C
        ADD   E, C
        LD    Y, [E+__gr_pixels]        ; as many pixels as it is wide
        ADD   C, A
        ST    [X], C
        LD    D, [X+26]
        TST   D
        JNE   .plain
        SUB   D, A, 1
        SHR   D, D, 1                   ; a third of x, rounded down
        SUB   A, D
        SUB   A, D
        SUB   A, D                      ; and the rest, the place in the tryte
        LD    E, [X+2]
        LD    FP, [X+18]
        ADD   D, E
        LD    X, [X+20]
        CALL  __gr_place
        JMP   .letter
.plain: LD    D, [X+2]
        ADD   D, A
        LD    FP, [X+18]
        LD    X, [X+20]
        CALL  __gr_cells                ; draw.asm
        JMP   .letter
.done:  POP   FP
        POP   Y
        POP   X
        RET
        .endfunc
