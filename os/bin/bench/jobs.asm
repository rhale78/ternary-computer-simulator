; jobs.asm - small pieces of machine code for BENCH. Each function runs a number of instructions of one kind that is
; known exactly (the counts stand in main.c), so that the cycles can be divided by it.

        .bss
bench_data:   .space 486                ; chance fills it: 243 words, negative, 0 or positive

        .text
        .func job_none                  ; the loops below with nothing in them. This is taken off.
job_none:
        MOV   A, 0
        MOV   B, 27
.loop:  DJNZ  B, .loop
        RET
        .endfunc

        .macro NINE_SUMS
        ADD   A, 1
        ADD   A, 1
        ADD   A, 1
        ADD   A, 1
        ADD   A, 1
        ADD   A, 1
        ADD   A, 1
        ADD   A, 1
        ADD   A, 1
        .endm

        .func job_sum               ; each sum needs the one before
job_sum:
        MOV   A, 0
        MOV   B, 27
.loop:
        NINE_SUMS
        NINE_SUMS
        NINE_SUMS
        DJNZ  B, .loop
        RET
        .endfunc

        .func job_load               ; a word that lies in the data cache
job_load:
        MOV   B, 27
.loop:
        LD    A, [bench_data]
        LD    C, [bench_data+2]
        LD    D, [bench_data+4]
        LD    A, [bench_data]
        LD    C, [bench_data+2]
        LD    D, [bench_data+4]
        LD    A, [bench_data]
        LD    C, [bench_data+2]
        LD    D, [bench_data+4]
        DJNZ  B, .loop
        RET
        .endfunc

        .func job_use               ; the next instruction needs the word at once
job_use:
        MOV   B, 27
.loop:
        LD    A, [bench_data]
        ADD   C, A
        LD    A, [bench_data]
        ADD   C, A
        LD    A, [bench_data]
        ADD   C, A
        LD    A, [bench_data]
        ADD   C, A
        LD    A, [bench_data]
        ADD   C, A
        DJNZ  B, .loop
        RET
        .endfunc

        .func job_store               ; every store goes to memory
job_store:
        MOV   B, 27
.loop:
        ST    [bench_data], A
        ST    [bench_data], A
        ST    [bench_data], A
        ST    [bench_data], A
        ST    [bench_data], A
        ST    [bench_data], A
        ST    [bench_data], A
        ST    [bench_data], A
        ST    [bench_data], A
        DJNZ  B, .loop
        RET
        .endfunc

        .func job_multiply               ; 20 cycles in the Execute stage
job_multiply:
        MOV   A, 5
        MOV   D, 7
        MOV   B, 27
.loop:
        MUL   A, D
        MUL   A, D
        MUL   A, D
        MUL   A, D
        MUL   A, D
        MUL   A, D
        MUL   A, D
        MUL   A, D
        MUL   A, D
        DJNZ  B, .loop
        RET
        .endfunc

        .func job_divide               ; the same
job_divide:
        MOV   A, 5000
        MOV   D, -1
        MOV   B, 27
.loop:
        DIV   A, D
        DIV   A, D
        DIV   A, D
        DIV   A, D
        DIV   A, D
        DIV   A, D
        DIV   A, D
        DIV   A, D
        DIV   A, D
        DJNZ  B, .loop
        RET
        .endfunc

        .func job_steady                ; a branch that goes the same way but once
job_steady:
        MOV   B, 243
.loop:  DJNZ  B, .loop
        RET
        .endfunc

        .func job_chance                ; one branch in three goes the other way, and nobody knows which
job_chance:
        PUSH  X
        MOV   X, bench_data
        MOV   B, 243
        MOV   C, 0
.loop:  LD    A, [X]+
        TST   A
        JEQ   .next
        ADD   C, 1
.next:  DJNZ  B, .loop
        POP   X
        RET
        .endfunc

        .func job_call               ; there and back
job_call:
        MOV   B, 27
.loop:
        CALL  .back
        CALL  .back
        CALL  .back
        CALL  .back
        CALL  .back
        CALL  .back
        CALL  .back
        CALL  .back
        CALL  .back
        DJNZ  B, .loop
        RET
.back:  RET
        .endfunc

        .func job_walk                  ; int job_walk(int *from, int words): reads one word after the other
job_walk:
        PUSH  X
        LD    X, [SP+4]
        LD    B, [SP+6]
        MOV   A, 0
.loop:  LD    C, [X]+
        ADD   A, C
        DJNZ  B, .loop
        POP   X
        RET
        .endfunc

        .func job_copy                  ; void job_copy(int *to, int *from, int words)
job_copy:
        PUSH  X
        PUSH  Y
        LD    X, [SP+6]
        LD    Y, [SP+8]
        LD    B, [SP+10]
.loop:  LD    A, [Y]+
        ST    [X]+, A
        DJNZ  B, .loop
        POP   Y
        POP   X
        RET
        .endfunc
