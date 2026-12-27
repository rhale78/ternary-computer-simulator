; sweep.asm - the inner loops of the memory tests, and a few instructions that C does not have.

        .bss
sweep_bad:    .space 2
kept_flags:   .space 2
kept_features: .space 2

        .text

; int sweep(int address, int words, int features)
; Tests words of the memory without losing what is in them. Adding 1 to every trit without carry (XOR) turns - into 0,
; 0 into + and + into -. Three times of that, and each trit has had all three states and is back at its first one. After
; every step the word is read again. Returns how many words were wrong; sweep_bad is the address of the first.
; Kernel mode: this goes through pages of others, and the handler of the page guard may lie in one of them.
; features: CFG without the data cache, or that would answer in place of the memory.

        .func sweep
sweep:  PUSH  X
        PUSH  Y
        PUSH  FP
        LD    D, [SP+8]
        LD    E, [SP+10]
        LD    B, [SP+12]
        MFS   A, FLAGS
        ST    [kept_flags], A
        MOV   A, -36
        MTS   FLAGS, A                  ; from here on nobody else runs
        MFS   A, CFG
        ST    [kept_features], A
        MTS   CFG, B
        MOV   C, 193710244
        MOV   FP, 0                     ; how many
        MOV   Y, 0                      ; the first
sweep_first:
.next:  LD    A, [D]
        MOV   X, A
        XOR   A, C
        ST    [D], A
        LD    B, [D]
        CMP   A, B
        JNE   .bad
        XOR   A, C
        ST    [D], A
        LD    B, [D]
        CMP   A, B
        JNE   .bad
        XOR   A, C
        ST    [D], A
        LD    B, [D]
        CMP   A, B
        JNE   .bad
.good:  ADD   D, D, 2
        DJNZ  E, .next
        JMP   .end
.bad:   ST    [D], X
        ADD   FP, FP, 1
        CMP   FP, 1
        JNE   .good
        MOV   Y, D
        JMP   .good
.end:
sweep_end:
        LD    A, [kept_features]
        MTS   CFG, A
        LD    A, [kept_flags]
        MTS   FLAGS, A
        TST   FP
        JEQ   .fine
        ST    [sweep_bad], Y
.fine:  MOV   A, FP
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

; int sweep_mark(int *at, int words, int mask): writes to each word its own address, every trit times one of the mask
        .func sweep_mark
sweep_mark:
        LD    D, [SP+2]
        LD    E, [SP+4]
        LD    B, [SP+6]
.next:  MOV   A, D
        MSK   A, B
        ST    [D]+, A
        DJNZ  E, .next
        RET
        .endfunc

; int sweep_check(int *at, int words, int mask): how many words do not hold that; sweep_bad is the first
        .func sweep_check
sweep_check:
        LD    D, [SP+2]
        LD    E, [SP+4]
        LD    B, [SP+6]
        MOV   A, 0
        PUSH  A
.next:  MOV   A, D
        MSK   A, B
        LD    C, [D]+
        CMP   A, C
        JEQ   .good
        LD    A, [SP]
        ADD   A, A, 1
        ST    [SP], A
        CMP   A, 1
        JNE   .good
        SUB   A, D, 2
        ST    [sweep_bad], A
.good:  DJNZ  E, .next
        POP   A
        RET
        .endfunc

; int sweep_march(int *at, int words, int old, int new, int step): one walk of the march test. Every word must still hold
; `old` and gets `new`. step is 2 or -2, and `at` the first word of the walk. Returns how many were wrong; sweep_bad is the
; first of them.
        .func sweep_march
sweep_march:
        PUSH  X
        PUSH  Y
        LD    D, [SP+6]
        LD    E, [SP+8]
        LD    B, [SP+10]
        LD    C, [SP+12]
        LD    X, [SP+14]
        MOV   Y, 0
.next:  LD    A, [D]
        ST    [D], C
        CMP   A, B
        JNE   .bad
.good:  ADD   D, X
        DJNZ  E, .next
        MOV   A, Y
        POP   Y
        POP   X
        RET
.bad:   ADD   Y, Y, 1
        CMP   Y, 1
        JNE   .good
        ST    [sweep_bad], D
        JMP   .good
        .endfunc

        .func read_cycles
read_cycles:
        MFS   A, CYC
        RET
        .endfunc

        .func read_features
read_features:
        MFS   A, CFG
        RET
        .endfunc

        .func read_vectors
read_vectors:
        MFS   A, IVEC
        RET
        .endfunc

        .func write_features
write_features:
        LD    A, [SP+2]
        MTS   CFG, A
        RET
        .endfunc

        .func interrupts_off
interrupts_off:
        DI
        RET
        .endfunc

        .func interrupts_on
interrupts_on:
        EI
        RET
        .endfunc
