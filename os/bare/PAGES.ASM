; Gives a program eight pages, though only three of them fit into memory
; Demand paging: a page comes into memory when the program needs it. The program
; at the end of this file knows nothing about that. It uses virtual addresses,
; and the kernel here lays its pages into three frames of memory, turn by turn.
; The rest waits in the upper RAM, which stands for a disk.
; The screen shows one row for each frame and one letter for each page that came.
        .equ PAGE, 729                  ; trytes in a page, and in a frame
        .equ MIDDLE, 364                ; from the middle of a page to its ends
        .equ MAP, 729                   ; CFG trit 6: programs use virtual addresses

        .equ CODE_PAGE, 500             ; virtual: the program itself
        .equ CODE_FRAME, 20             ; and where it really is
        .equ DATA_PAGE, 700             ; virtual: its table, pages 700 to 707
        .equ PAGES, 8
        .equ FRAME, 30                  ; the three frames are 30, 31 and 32
        .equ FRAMES, 3                  ; try 1 to 8
        .equ STORE, 3281                ; the "disk": frames 3281 to 3288

        .equ VECTORS, 4 * 729           ; must be a multiple of 729
        .equ SCREEN, 1594323 + 2 * 80 * 10      ; line 10 of the screen
        .equ LETTER, 'A' + 19683 * (13 + 27 * -13)      ; white on black

_start:
        MOV   A, VECTORS
        MTS   IVEC, A
        MFS   A, CFG                    ; the caches and the pipeline stay
        ADD   A, MAP
        MTS   CFG, A                    ; for programs only, not for the kernel
        MOV   A, PAGE * CODE_PAGE - MIDDLE
        MTS   EPC, A                    ; the program begins with its first tryte
        MOV   A, 27 - 9
        MTS   EFL, A                    ; mode +: ordinary; no interrupts
        MOV   A, 0
        RETI                            ; the guard is empty, so this misses

; --- The program needs a page that the guard does not know ----------------------
missing:
        ST    [save_a], A
        ST    [save_b], B
        ST    [save_c], C
        ST    [save_x], X
        MFS   A, CAUSE
        SHR   A, 6                      ; the number of the page
        MOV   B, CODE_FRAME
        MOV   C, 0
        CMP   A, CODE_PAGE              ; the code always has its frame
        JEQ   enter
        CALL  find
        CMP   B, FRAMES
        JLT   known                     ; in memory, only the guard forgot it

        LD    B, [next]                 ; the frame that is longest in use
        ADD   C, B, 1                   ; and the one after it is next
        CMP   C, FRAMES
        JLT   turn
        MOV   C, 0
turn:   ST    [next], C
        CALL  replace
        MOV   A, -1                     ; the old page must leave the guard: a -
        MTS   CAUSE, A                  ; in the lowest trit empties all of it
        MFS   A, SCR0                   ; page
        MFS   B, SCR1                   ; frame

known:  MOV   X, dirty
        ADD   X, B
        LDT   C, [X]                    ; 1 when it has been written to
        ADD   B, FRAME
enter:  MTS   CYC, B                    ; first the frame ...
        SHL   A, 6
        ADD   A, C                      ; ... then the page: + may write, 0 only read
        MTS   CAUSE, A
        LD    A, [save_a]
        LD    B, [save_b]
        LD    C, [save_c]
        LD    X, [save_x]
        RETI                            ; runs the instruction once more

; --- The first store to a page: from now on its copy in the store is old ---------
written:
        ST    [save_a], A
        ST    [save_b], B
        ST    [save_c], C
        ST    [save_x], X
        MFS   A, CAUSE
        SHR   A, 6
        CALL  find
        MOV   X, dirty
        ADD   X, B
        MOV   C, 1
        STT   [X], C
        JMP   known

; B = which of the three frames holds page A, or FRAMES
find:   MOV   X, holds
        MOV   B, 0
look:   LD    C, [X]+
        CMP   C, A
        RETEQ
        ADD   B, 1
        CMP   B, FRAMES
        JLT   look
        RET

; Writes the page in frame B back if it was changed, and brings in page A
replace:
        MTS   SCR0, A
        MTS   SCR1, B
        MOV   X, dirty
        ADD   X, B
        LDT   C, [X]
        CMP   C, 0
        JEQ   clean
        MOV   C, 0
        STT   [X], C
        LD    A, [writes]
        ADD   A, 1
        ST    [writes], A
        CALL  slot
        LD    A, [X]                    ; the page that has to go
        ADD   A, STORE - DATA_PAGE
        ADD   B, FRAME
        CALL  copy                      ; from frame B to frame A
clean:
        MFS   A, SCR0
        MFS   B, SCR1
        CALL  slot
        ST    [X], A
        ADD   A, LETTER - DATA_PAGE     ; A for page 700, B for 701 ...
        LD    C, [loads]
        MOV   X, 160
        MUL   X, B
        ADD   X, SCREEN
        ADD   X, C
        ADD   X, C
        ST    [X], A                    ; in the row of its frame
        ADD   C, 1
        ST    [loads], C
        ADD   A, STORE - LETTER
        ADD   X, B, FRAME               ; and now from the store to the frame
        MOV   B, A
        MOV   A, X

; Copies all of frame B to frame A
copy:   SHL   A, 6
        SHL   B, 6
        SUB   A, MIDDLE
        SUB   B, MIDDLE
        MOV   X, PAGE
byte:   LDT   C, [B]+
        STT   [A]+, C
        DJNZ  X, byte
        RET

; X = where the table says what frame B holds
slot:   MOV   X, holds
        ADD   X, B
        ADD   X, B
        RET

holds:  .word -1, -1, -1, -1, -1, -1, -1, -1    ; the page in each frame: room for PAGES
dirty:  .tryte 0, 0, 0, 0, 0, 0, 0, 0   ; 1: changed since it came
next:   .word 0                         ; the frame for the next page
loads:  .word 0                         ; pages brought in
writes: .word 0                         ; pages written back
save_a: .word 0
save_b: .word 0
save_c: .word 0
save_x: .word 0

        .org  VECTORS - 54              ; nine trytes for each vector
        JMP   missing                   ; -6: the program ran into the page
        .org  VECTORS - 45
        JMP   written                   ; -5: it stored to a page that may be read
        .org  VECTORS - 36
        JMP   missing                   ; -4: it loads or stores there
        .org  VECTORS + 9
        HLT                             ; INT 1: the end, and A is the sum

; --- The program. It stands in frame 20 and believes to be in page 500 -----------
        .equ TABLE, PAGE * DATA_PAGE - MIDDLE
        .equ STEP, 81                   ; nine words in each page
        .org  PAGE * CODE_FRAME - MIDDLE
        MOV   X, TABLE                  ; writes 1, 2, 3 ... 72 into all pages
        MOV   B, 1
fill:   ST    [X], B
        ADD   X, STEP
        ADD   B, 1
        CMP   B, 9 * PAGES
        JLE   fill
        MOV   X, TABLE                  ; and adds them up
        MOV   B, 9 * PAGES
        MOV   A, 0
sum:    LD    C, [X]
        ADD   A, C
        ADD   X, STEP
        DJNZ  B, sum
        INT   1                         ; A = 72 * 73 / 2 = 2628
