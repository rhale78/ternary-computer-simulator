; draw.asm - the inner loops for lines, circles and sprites in both graphics modes, and for rectangles and letters in normal
; graphics, where a pixel is a tryte. What fine graphics needs for those is in fine.asm.
;
; Macros stand inside the functions that use them, twice if need be: the library goes to the machine function by function.
;
; graph.c cuts everything to the screen first and leaves what the loops need in __gr_job, in words. Each function says what.

        .text

; --- lines ------------------------------------------------------------------------------------------------------------
; One step per pixel in the long direction. B says whether the next one goes sideways as well: when it is below 0.
;    0 address of the first pixel   2 colour        4 the long step   6 the long and the sideways step together
;    8 pixels                      10 B at the start   12 what a long step takes from B   14 what both steps add to it

        .func __gr_line0                ; void __gr_line0(void): normal graphics
__gr_line0:
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   FP, __gr_job
        LD    D, [FP]
        LD    A, [FP+2]
        LD    X, [FP+4]
        LD    Y, [FP+6]
        LD    E, [FP+8]
        LD    C, [FP+12]
        LD    B, [FP+10]
        LD    FP, [FP+14]
        TST   B
.pixel: STT   [D], A                    ; changes no flag: S is still the sign of B
        JLT   .both
        ADD   D, X
        SUB   B, C
        DJNZ  E, .pixel
        JMP   .done
.both:  ADD   D, Y
        ADD   B, FP
        DJNZ  E, .pixel
.done:  POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

; In fine graphics Y has three 1s in the place of the pixel: 13, 351 or 9477. Here word 2 is the colour in all three pixels
; of a tryte, 4 the step from row to row, 6 the direction of x (1 or -1), and 16 is 1 when the line is longer than it is high.

        .func __gr_line1                ; void __gr_line1(void): fine graphics. Y comes in word 18
        .macro GR_PLOT    ; the pixel Y of the tryte [D] gets the colour X
        LDT   A, [D]
        MOV   C, A
        MSK   C, Y
        SUB   A, C                      ; without the old one
        MOV   C, X
        MSK   C, Y
        ADD   A, C
        STT   [D], A
        .endm
        .macro GR_RIGHT
        SHL   Y, Y, 3
        CMP   Y, 9841
        JLE   .same
        MOV   Y, 13                     ; the first pixel of the next tryte
        ADD   D, D, 1
.same:
        .endm
        .macro GR_LEFT
        SHR   Y, Y, 3
        JNE   .same
        MOV   Y, 9477                   ; the last one of the tryte before
        SUB   D, D, 1
.same:
        .endm
        .macro GR_DOWN    ; or up
        LD    C, [FP+4]
        ADD   D, C
        .endm
        .macro GR_ONLY
        LD    C, [FP+12]
        SUB   B, C
        .endm
        .macro GR_BOTH
        LD    C, [FP+14]
        ADD   B, C
        .endm
__gr_line1:
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   FP, __gr_job
        LD    D, [FP]
        LD    X, [FP+2]
        LD    E, [FP+8]
        LD    B, [FP+10]
        LD    Y, [FP+18]
        LD    A, [FP+16]
        LD    C, [FP+6]
        TST   A
        JEQ   .high
        TST   C
        JLT   .left
.right: GR_PLOT
        GR_RIGHT
        TST   B
        JLT   .right2
        GR_ONLY
        DJNZ  E, .right
        JMP   .done
.right2:
        GR_DOWN
        GR_BOTH
        DJNZ  E, .right
        JMP   .done
.left:  GR_PLOT
        GR_LEFT
        TST   B
        JLT   .left2
        GR_ONLY
        DJNZ  E, .left
        JMP   .done
.left2: GR_DOWN
        GR_BOTH
        DJNZ  E, .left
        JMP   .done
.high:  TST   C
        JLT   .highleft
.highright:
        GR_PLOT
        GR_DOWN
        TST   B
        JLT   .highright2
        GR_ONLY
        DJNZ  E, .highright
        JMP   .done
.highright2:
        GR_RIGHT
        GR_BOTH
        DJNZ  E, .highright
        JMP   .done
.highleft:
        GR_PLOT
        GR_DOWN
        TST   B
        JLT   .highleft2
        GR_ONLY
        DJNZ  E, .highleft
        JMP   .done
.highleft2:
        GR_LEFT
        GR_BOTH
        DJNZ  E, .highleft
.done:  POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

; --- circles that lie wholly on the screen ----------------------------------------------------------------------------
; One eighth is computed, and each of its points is drawn in eight places. X and Y are the distances from the centre, and the
; rows that are X and Y away from it are kept as distances in memory.

        .func __gr_ring0                ; void __gr_ring0(void): normal graphics. 0 address of the centre, 2 colour, 8 radius
        .macro GR_NEXTPOINT other    ; E: the error, as in graph.c
        ADD   Y, Y, 1
        TST   E
        JLT   .less
        SUB   X, X, 1
        SUB   B, B, \other
        SUB   E, X
        SUB   E, X
.less:  ADD   E, Y
        ADD   E, Y
        ADD   E, E, 1
        ADD   C, C, \other
        .endm
__gr_ring0:
        PUSH  X
        PUSH  Y
        PUSH  FP
        LD    D, [__gr_job]
        LD    A, [__gr_job+2]
        LD    X, [__gr_job+8]
        MOV   Y, 0
        SHL   B, X, 5                   ; 243 times the radius: so far below the centre is the lowest point
        MOV   C, 0
        MOV   E, 1
        SUB   E, X
.point: MOV   FP, D                     ; four pixels in the rows Y above and below the centre ...
        ADD   FP, C
        ADD   FP, X
        STT   [FP], A
        SUB   FP, X
        SUB   FP, X
        STT   [FP], A
        SUB   FP, C
        SUB   FP, C
        STT   [FP], A
        ADD   FP, X
        ADD   FP, X
        STT   [FP], A
        MOV   FP, D                     ; ... and four in the rows X above and below it
        ADD   FP, B
        ADD   FP, Y
        STT   [FP], A
        SUB   FP, Y
        SUB   FP, Y
        STT   [FP], A
        SUB   FP, B
        SUB   FP, B
        STT   [FP], A
        ADD   FP, Y
        ADD   FP, Y
        STT   [FP], A
        GR_NEXTPOINT 243
        CMP   X, Y
        JGE   .point
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

        .func __gr_ring1                ; void __gr_ring1(void): fine graphics. 0 address of the centre's row, 2 colour in
        .macro GR_NEXTPOINT other    ; E: the error, as in graph.c
        ADD   Y, Y, 1
        TST   E
        JLT   .less
        SUB   X, X, 1
        SUB   B, B, \other
        SUB   E, X
        SUB   E, X
.less:  ADD   E, Y
        ADD   E, Y
        ADD   E, E, 1
        ADD   C, C, \other
        .endm
        .macro GR_PLOTAT    ; the pixel A of the row at address D. Changes A, C, D and E
        SUB   C, A, 1
        SHR   C, C, 1                   ; a third of x, rounded down
        ADD   D, C
        SUB   A, C
        SUB   A, C
        SUB   A, C                      ; the place in the tryte, 0 to 2
        ADD   A, A
        LD    E, [A+.places]
        LDT   A, [D]
        MOV   C, A
        MSK   C, E
        SUB   A, C
        LD    C, [FP+2]
        MSK   C, E
        ADD   A, C
        STT   [D], A
        .endm
__gr_ring1:                             ; three pixels, 4 x of the centre, 8 radius; 10, 12 and 14 are used here
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   FP, __gr_job
        LD    X, [FP+8]
        MOV   Y, 0
        MOV   C, 0                      ; 216 times Y and ...
        SHL   B, X, 5
        SHL   A, X, 3
        SUB   B, A                      ; ... 216 times X: 243 less 27
        MOV   E, 1
        SUB   E, X
.point: ST    [FP+10], B
        ST    [FP+12], C
        ST    [FP+14], E
        LD    B, [FP]                   ; the row Y below the centre
        ADD   B, C
        LD    A, [FP+4]
        ADD   A, X
        MOV   D, B
        GR_PLOTAT
        LD    A, [FP+4]
        SUB   A, X
        MOV   D, B
        GR_PLOTAT
        LD    C, [FP+12]
        SUB   B, C
        SUB   B, C
        LD    A, [FP+4]
        ADD   A, X
        MOV   D, B
        GR_PLOTAT
        LD    A, [FP+4]
        SUB   A, X
        MOV   D, B
        GR_PLOTAT
        LD    B, [FP]                   ; the row X below it
        LD    C, [FP+10]
        ADD   B, C
        LD    A, [FP+4]
        ADD   A, Y
        MOV   D, B
        GR_PLOTAT
        LD    A, [FP+4]
        SUB   A, Y
        MOV   D, B
        GR_PLOTAT
        LD    C, [FP+10]
        SUB   B, C
        SUB   B, C
        LD    A, [FP+4]
        ADD   A, Y
        MOV   D, B
        GR_PLOTAT
        LD    A, [FP+4]
        SUB   A, Y
        MOV   D, B
        GR_PLOTAT
        LD    B, [FP+10]
        LD    C, [FP+12]
        LD    E, [FP+14]
        GR_NEXTPOINT 216
        CMP   X, Y
        JGE.L .point
        POP   FP
        POP   Y
        POP   X
        RET
.places:
        .word 13, 351, 9477
        .endfunc

; --- rectangles in normal graphics -------------------------------------------------------------------------------------

        .func __gr_rect                 ; void __gr_rect(void): 0 address, 2 colour in both trytes of a word, 4 from row to
__gr_rect:                              ; row, 8 rows, 12 width
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   E, __gr_job
        LD    FP, [E]
        LD    A, [E+2]
        LD    C, [E+4]
        LD    B, [E+8]
        LD    X, [E+12]
        CMP   X, 1
        JEQ   .thin
        MOV   Y, -1                     ; Y: how often eight trytes fit into a row, X: the rest
.count: ADD   Y, Y, 1
        SUB   X, X, 8
        JGE   .count
        ADD   X, X, 8
.row:   MOV   D, FP
        ADD   FP, C
        MOV   E, Y
        TST   E
        JEQ   .rest
.eight: ST    [D]+, A
        ST    [D]+, A
        ST    [D]+, A
        ST    [D]+, A
        DJNZ  E, .eight
.rest:  MOV   E, X
.two:   SUB   E, E, 2
        JLT   .last
        ST    [D]+, A
        JMP   .two
.last:  ADD   E, E, 2
        JEQ   .next
        STT   [D], A
.next:  DJNZ  B, .row
        JMP   .done
.thin:  STT   [FP], A
        ADD   FP, C
        DJNZ  B, .thin
.done:  POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

; --- letters and masks in normal graphics --------------------------------------------------------------------------------

; B: the mask, a word for each row with three 1s for a pixel that gets the colour. D: the address of its first pixel.
; X: the colour. Y: 1 in the trits of the pixels that may change. FP: rows. FP, X and Y are not saved here.
        .func __gr_cells
__gr_cells:
.row:   LD    A, [B]+
        MSK   A, Y
        JEQ   .next
        MOV   E, D
.pixel: MSK   C, A, 13
        JEQ   .leave
        STT   [E], X
.leave: ADD   E, E, 1
        SHR   A, A, 3
        JNE   .pixel                    ; until no pixel is left in this row
.next:  ADD   D, D, 243
        DJNZ  FP, .row
        RET
        .endfunc

        .func __gr_strip0               ; void __gr_strip0(void): one strip of a mask. 0 address, 2 mask, 8 rows, 10 colour,
__gr_strip0:                            ; 14 pixels that may change
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   E, __gr_job
        LD    D, [E]
        LD    B, [E+2]
        LD    FP, [E+8]
        LD    X, [E+10]
        LD    Y, [E+14]
        CALL  __gr_cells
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

; --- sprites: each trit chooses one of three colours -----------------------------------------------------------------------
;    0 address of the first pixel   2 its tryte in the picture   4 and 6 from row to row, screen and picture   8 rows
;   10 pixels to leave out in the first tryte   12 pixels in a row   14, 16, 18 the colours for -, 0 and +; above 9,841: none

        .func __gr_sprite0              ; void __gr_sprite0(void): normal graphics
        .macro GR_NEXTNINE    ; A: the next tryte of the picture, E: how many of its pixels are wanted
        LDT   A, [B]+
        LD    C, [X+20]
        MOV   E, 9
        CMP   C, 9
        JGE   .whole
        MOV   E, C
.whole: SUB   C, E
        ST    [X+20], C
        .endm
        .macro GR_NEXTROW again
        LD    D, [X]
        LD    C, [X+4]
        ADD   D, C
        ST    [X], D
        LD    B, [X+2]
        LD    C, [X+6]
        ADD   B, C
        ST    [X+2], B
        LD    E, [X+8]
        SUB   E, E, 1
        ST    [X+8], E
        JNE   \again
        .endm
__gr_sprite0:
        PUSH  X
        MOV   X, __gr_job
        LD    D, [X]
        LD    B, [X+2]
.row:   LD    C, [X+12]
        LDT   A, [B]+
        LD    E, [X+10]
        TST   E
        JEQ   .first
        NEG   E, E
        SHL   A, E                      ; what is cut off on the left
        NEG   E, E
.first: SUB   E, E, 9
        NEG   E, E                      ; so many are left in this tryte
        CMP   E, C
        JLE   .fits
        MOV   E, C
.fits:  SUB   C, E
        ST    [X+20], C
.pixel: MSK   C, A, 1
        ADD   C, C
        ADD   C, X
        LD    C, [C+16]
        CMP   C, 9841
        JGT   .leave
        STT   [D], C
.leave: ADD   D, D, 1
        SHR   A, A, 1
        DJNZ  E, .pixel
        LD    C, [X+20]
        TST   C
        JEQ   .next
        GR_NEXTNINE
        JMP   .pixel
.next:  GR_NEXTROW .row
        POP   X
        RET
        .endfunc

        .func __gr_sprite1              ; void __gr_sprite1(void): fine graphics. Word 22 has the place of the first pixel, as Y
        .macro GR_RIGHT
        SHL   Y, Y, 3
        CMP   Y, 9841
        JLE   .same
        MOV   Y, 13                     ; the first pixel of the next tryte
        ADD   D, D, 1
.same:
        .endm
        .macro GR_NEXTNINE    ; A: the next tryte of the picture, E: how many of its pixels are wanted
        LDT   A, [B]+
        LD    C, [X+20]
        MOV   E, 9
        CMP   C, 9
        JGE   .whole
        MOV   E, C
.whole: SUB   C, E
        ST    [X+20], C
        .endm
        .macro GR_NEXTROW again
        LD    D, [X]
        LD    C, [X+4]
        ADD   D, C
        ST    [X], D
        LD    B, [X+2]
        LD    C, [X+6]
        ADD   B, C
        ST    [X+2], B
        LD    E, [X+8]
        SUB   E, E, 1
        ST    [X+8], E
        JNE   \again
        .endm
__gr_sprite1:                           ; in __gr_line1, and each colour stands in three pixels
        PUSH  X
        PUSH  Y
        PUSH  FP
        MOV   X, __gr_job
        LD    D, [X]
        LD    B, [X+2]
.row:   LD    Y, [X+22]
        LD    C, [X+12]
        LDT   A, [B]+
        LD    E, [X+10]
        TST   E
        JEQ   .first
        NEG   E, E
        SHL   A, E
        NEG   E, E
.first: SUB   E, E, 9
        NEG   E, E
        CMP   E, C
        JLE   .fits
        MOV   E, C
.fits:  SUB   C, E
        ST    [X+20], C
.pixel: MSK   C, A, 1
        ADD   C, C
        ADD   C, X
        LD    C, [C+16]
        CMP   C, 9841
        JGT   .leave
        MSK   C, Y
        LDT   FP, [D]
        ADD   C, FP
        MSK   FP, Y
        SUB   C, FP
        STT   [D], C
.leave: GR_RIGHT
        SHR   A, A, 1
        DJNZ  E, .pixel
        LD    C, [X+20]
        TST   C
        JEQ   .next
        GR_NEXTNINE
        JMP   .pixel
.next:  GR_NEXTROW .row
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc
