; swap.asm - the exchange that every lock of <thread.h> is made of.
;
; int __swap_if(int *word, int old, int new)    if the word is `old`, it is `new` now; returns 1 when it was
;
; A timer interrupt between the LD and the ST would be fatal: two threads could both find a lock open and both take
; it. A program may not turn the interrupts off. So the kernel helps. When it lets another thread run and finds that this
; one was stopped behind __swap_first and has not done the ST yet, it sends it back to __swap_first. It reads the word
; again, and nothing has happened in between. Until the ST nothing is changed, so starting again does no harm; behind the
; ST the exchange is done.
;
; 2026-12-26: this function was called __swap. That is now the name of the exchange in one instruction, SWP. These locks
; cannot use it: SWP always writes, and the word of a mutex must stay when somebody else has it, for it says who that is.

        .text
        .func __swap_if
__swap_if:
        LD    B, [SP+2]
        LD    C, [SP+4]
        LD    D, [SP+6]
__swap_first:
        LD    A, [B]
        CMP   A, C
        JNE   __swap_other
        ST    [B], D
__swap_done:
        MOV   A, 1
        RET
__swap_other:
        MOV   A, 0
        RET
        .endfunc
