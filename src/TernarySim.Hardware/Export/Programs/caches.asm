; Check program 3: switches pipeline, forwarding, prediction and both caches on through CFG and gives them work: jumps with a
; pattern, a load followed by its use, stores to cached addresses, addresses that share a cache row, and code that was just written.
        .equ ALL, 121               ; PIPE + FWD + BP + ICACHE + DCACHE
        .equ CLEAR, 6561            ; empties both caches
        .equ DATA, 1000
        .equ FAR, 1000 + 2187       ; three times 729 further on: the same rows in the caches
        .equ CODE, 3000

_start: MOV   SP, 5000
        MOV   E, ALL + CLEAR
        MTS   CFG, E

        MOV   X, DATA
        MOV   C, 15
.fill:  MOV   A, C
        MUL   A, C
        ST    [X]+, A
        DJNZ  C, .fill

        MOV   D, 3                  ; three times over the same data: misses first, then hits
        MOV   B, 0
.again: MOV   X, DATA
        MOV   Y, FAR
        MOV   C, 15
.copy:  LD    A, [X]
        ADD   B, A                  ; needs the value that was just loaded
        ST    [Y], B
        LD    E, [Y]                ; the store must be visible at once
        SUB   E, A
        ST    [X], E                ; and must change the cached copy
        MSK   A, C, 1               ; the lowest trit of the counter: -, 0, + in turn
        BR3   .less, .more
        ADD   B, B, 1
        JMP   .next
.less:  SUB   B, B, 2
        JMP   .next
.more:  ADD   B, B, 3
.next:  ADD   X, X, 2
        ADD   Y, Y, 2
        DJNZ  C, .copy
        DJNZ  D, .again
        STA   [100], B

        MOV   X, routine            ; copy a routine to RAM, run it, change it, run it again
        MOV   Y, CODE
        MOV   C, routine_end - routine
.move:  LDT   A, [X]+
        STT   [Y]+, A
        DJNZ  C, .move
        MOV   E, ALL + CLEAR
        MTS   CFG, E
        MOV   D, CODE
        MOV   A, 0
        CALL  [D]
        STA   [102], A
        MOV   B, 200
        STTA  [CODE + 1], B         ; the constant of the first instruction
        MOV   E, ALL + CLEAR
        MTS   CFG, E
        MOV   A, 0
        CALL  [D]
        STA   [104], A
        MOV   E, 0                  ; everything off again
        MTS   CFG, E
        LD    A, [DATA]
        STA   [106], A
        HLT

routine:
        ADD   A, A, 100
        MOV   C, 10
.loop:  ADD   A, C
        DJNZ  C, .loop
        RET
routine_end:
