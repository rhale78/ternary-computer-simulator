; crt0.asm - the first code of every program, and the few library functions that are worth writing in assembly.
;
; The kernel starts a program with A = argc, B = argv and SP at the top of the stack. __libc_start (start.c)
; sets up the environment, calls main and passes its result to exit, so the CALL below never returns.

        .text
_start:
        PUSH  B
        PUSH  A
        CALL  __libc_start

; --- memory ---------------------------------------------------------------------------------------------
; No frame is needed: the arguments are at [SP+2], [SP+4], [SP+6]. A to E may be changed freely.
;
; Large blocks go to the block mover of the board, by way of the kernel. The limits were measured on 2026-12-25, see
; "Large blocks" in docs/os/c-library.md.

        .equ  COPY_LARGE, 2916          ; from here on the chip is faster
        .equ  FILL_LARGE, 19683

        .func __blockmove               ; D to, B from, C trytes, E: 1 fills with A. JEQ after it: the kernel has done it
__blockmove:                            ; B, C and D stay
        PUSH  A                         ; struct blockmove of sys.h, the last field first
        PUSH  E
        MOV   A, 0
        PUSH  A
        PUSH  A
        MOV   A, 1
        PUSH  A
        PUSH  C
        PUSH  B
        PUSH  D
        MFS   A, FLAGS                  ; kernel mode: a program on the bare machine, and nobody to ask
        CMP   A, -13
        JLT   .back
        MOV   A, 74                     ; SYS_BLOCKMOVE
        MOV   B, SP
        INT   33
        LD    B, [SP+2]
.back:  ADD   SP, 16
        TST   A
        RET
        .endfunc

; 2026-12-26: __largemove is gone. It also sent copies from 243 trytes on to the kernel when the blocks lie nearly a multiple
; of 19,683 trytes apart, because the page guard had one entry for all such pages. It keeps three of them now, and for
; 243 trytes the call was the slower way (3,230 cycles against 800).

        .func memcpy                    ; void *memcpy(void *to, const void *from, int count)
memcpy:
        LD    D, [SP+2]
        LD    B, [SP+4]
        LD    C, [SP+6]
        CMP   C, COPY_LARGE
        JGE   .large
.self:  DIV   E, C, 8                   ; whole blocks of 4 words
        JLE   .rest
.block: LD    A, [B]+
        ST    [D]+, A
        LD    A, [B]+
        ST    [D]+, A
        LD    A, [B]+
        ST    [D]+, A
        LD    A, [B]+
        ST    [D]+, A
        DJNZ  E, .block
.rest:  MOD   E, C, 8                   ; and the odd trytes at the end
        JLE   .done
.tail:  LDT   A, [B]+
        STT   [D]+, A
        DJNZ  E, .tail
.done:  LD    A, [SP+2]
        RET
.large: MOV   E, 0
        CALL  __blockmove
        JNE   .self
        JMP   .done
        .endfunc

        .func memmove                   ; like memcpy, but the two blocks may overlap
memmove:
        LD    D, [SP+2]
        LD    B, [SP+4]
        CMP   D, B
        JLE   memcpy                    ; moving down: copying forwards is safe, and the arguments match
        LD    C, [SP+6]
        CMP   C, COPY_LARGE
        JGE   .large
.self:  ADD   D, C                      ; moving up: start at the end and walk backwards
        ADD   B, C
        DIV   E, C, 2
        JLE   .rest
.word:  LD    A, -[B]
        ST    -[D], A
        DJNZ  E, .word
.rest:  MOD   E, C, 2
        JLE   .done
        LDT   A, -[B]
        STT   -[D], A
.done:  LD    A, [SP+2]
        RET
.large: MOV   E, 0
        CALL  __blockmove
        JNE   .self
        JMP   .done
        .endfunc

        .func memset                    ; void *memset(void *to, int value, int count)
memset:
        LD    D, [SP+2]
        LD    A, [SP+4]
        LD    C, [SP+6]
        CMP   C, FILL_LARGE
        JGE   .large
.self:  SHL   A, A, 9                   ; keep the low tryte only ...
        SHR   A, A, 9
        MUL   A, A, 19684               ; ... and repeat it in the high tryte: 19684 = 3^9 + 1
        DIV   E, C, 8
        JLE   .rest
.block: ST    [D]+, A
        ST    [D]+, A
        ST    [D]+, A
        ST    [D]+, A
        DJNZ  E, .block
.rest:  MOD   E, C, 8
        JLE   .done
.tail:  STT   [D]+, A
        DJNZ  E, .tail
.done:  LD    A, [SP+2]
        RET
.large: MOV   E, 1
        CALL  __blockmove
        JEQ   .done
        LD    A, [SP+4]
        JMP   .self
        .endfunc

        .func __blockfind               ; int __blockfind(const void *at, int count, int what, int how)
__blockfind:                            ; the answer of system call 75, or less than 0 on the bare machine
        MFS   A, FLAGS
        CMP   A, -13
        JLT   .none
        LD    B, [SP+2]
        LD    C, [SP+4]
        LD    D, [SP+6]
        LD    E, [SP+8]
        MOV   A, 75                     ; SYS_BLOCKFIND
        INT   33
        RET
.none:  MOV   A, -1
        RET
        .endfunc

; --- strings --------------------------------------------------------------------------------------------

        .func strlen                    ; int strlen(const char *s)
strlen:
        LD    A, [SP+2]
        MOV   B, A
.next:  LDT   C, [B]+
        TST   C                         ; loads do not change the flags
        JNE   .next
        SUB   A, B                      ; start - (address after the 0) ...
        NEG   A, A
        SUB   A, A, 1                   ; ... turned around, without the 0
        RET
        .endfunc

        .func strcpy                    ; char *strcpy(char *to, const char *from)
strcpy:
        LD    A, [SP+2]
        LD    B, [SP+4]
        MOV   D, A
.next:  LDT   C, [B]+
        STT   [D]+, C
        TST   C
        JNE   .next
        RET
        .endfunc

        .func strcmp                    ; int strcmp(const char *a, const char *b)
strcmp:
        LD    B, [SP+2]
        LD    C, [SP+4]
.next:  LDT   A, [B]+
        LDT   D, [C]+
        CMP   A, D
        JNE   .differ
        TST   A
        JNE   .next
        RET                             ; both ended: A is 0
.differ:
        SUB   A, D
        RET
        .endfunc

; --- setjmp ---------------------------------------------------------------------------------------------

        .func setjmp                    ; int setjmp(jmp_buf where)
setjmp:
        LD    A, [SP+2]
        ST    [A], X
        ST    [A+2], Y
        ST    [A+4], FP
        ST    [A+6], SP
        LD    B, [SP]                   ; the return address
        ST    [A+8], B
        MOV   A, 0
        RET
        .endfunc

        .func longjmp                   ; void longjmp(jmp_buf where, int value)
longjmp:
        LD    B, [SP+2]
        LD    A, [SP+4]
        TST   A
        JNE   .go
        MOV   A, 1                      ; setjmp must not seem to return for the first time again
.go:    LD    X, [B]
        LD    Y, [B+2]
        LD    FP, [B+4]
        LD    SP, [B+6]
        LD    C, [B+8]
        ST    [SP], C                   ; the slot may have been reused, so put the address back
        RET
        .endfunc
