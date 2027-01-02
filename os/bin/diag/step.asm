; step.asm - runs one instruction on its own. All nine registers and the flags are loaded from memory, then comes the
; instruction that C has written to step_code, and then everything is stored again. So a test sees all that an
; instruction does, also what it should not do: a register that has nothing to do with it must stay as it was.
;
; Interrupts are off, because SP holds a test number for a while and nobody could save anything on such a stack.

        .bss
step_in:      .space 18
step_out:     .space 18
step_flags:   .space 2
step_after:   .space 2
step_path:    .space 2
step_epc:     .space 2
step_efl:     .space 2
step_cause:   .space 2
step_vectors: .space 2
step_guard:   .space 2
step_pages:   .space 2
step_features: .space 2
old_features: .space 2
old_stack:    .space 2
old_flags:    .space 2
old_vectors:  .space 2

        .text
step_run:
        PUSH  X
        PUSH  Y
        PUSH  FP
        MFS   A, FLAGS
        ST    [old_flags], A
        DI
        MOV   A, -36                    ; kernel mode: no page is refused while the picture is loaded
        MTS   FLAGS, A
        ST    [old_stack], SP
        MFS   A, IVEC
        ST    [old_vectors], A
        LD    A, [step_vectors]
        MTS   IVEC, A                   ; a trap leads to step_trap, whatever goes wrong
        MOV   A, -1                     ; the guard knows the pages of the variables above and of this code, each in the
        MTS   CAUSE, A                  ; frame with its own number, and nothing else
        MOV   A, step_in
        CALL  own_page
        MOV   A, old_vectors+1          ; the last tryte: a word on the border of two pages needs both
        CALL  own_page
        MOV   A, step_code
        CALL  own_page
        MOV   A, step_end
        CALL  own_page
        MOV   A, step_in                ; the fourth entry goes into the group of the first and can have driven it out, when
        CALL  own_page                  ; the numbers of the two pages agree in two trits. The fifth one cannot hurt the others
        LD    A, [step_guard]           ; and one entry that the test has asked for
        TST   A
        JEQ   .none
        MTS   CAUSE, A
.none:  LD    C, [step_pages]           ; or several: entry, frame, entry, frame ... 0
        TST   C
        JEQ   .last
.more:  LD    A, [C]+
        TST   A
        JEQ   .last
        LD    B, [C]+
        MTS   CYC, B                    ; written, this is FRAME
        MTS   CAUSE, A
        JMP   .more
.last:  MFS   A, CFG
        ST    [old_features], A
        LD    B, [step_features]        ; such as + 729 for MAP
        ADD   A, B
        ADD   A, 6561                   ; the instruction has just been written: the caches must not know an old one
        MTS   CFG, A
        LD    A, [step_epc]
        MTS   EPC, A
        LD    A, [step_efl]
        MTS   EFL, A
        LD    FP, [step_in+2]
        LD    Y, [step_in+4]
        LD    X, [step_in+6]
        LD    B, [step_in+10]
        LD    C, [step_in+12]
        LD    D, [step_in+14]
        LD    E, [step_in+16]
        LD    SP, [step_in]
        LD    A, [step_flags]
        MTS   FLAGS, A
        LD    A, [step_in+8]
step_code:
        NOP
        NOP
        NOP
        ST    [step_out+8], A
        MOV   A, 0
        ST    [step_path], A
        MOV   A, joined                 ; as an address: with MAP on this code may run in another page than it lies in
        JMP   [A]
step_left:
        ST    [step_out+8], A
        MOV   A, -1
        ST    [step_path], A
        MOV   A, joined
        JMP   [A]
step_right:
        ST    [step_out+8], A
        MOV   A, 1
        ST    [step_path], A
        MOV   A, joined
        JMP   [A]
step_trap:                              ; a vector of ours leads here, in kernel mode
        ST    [step_out+8], A
        MFS   A, CAUSE
        ST    [step_cause], A
        MFS   A, EPC
        ST    [step_epc], A
        MFS   A, EFL
        ST    [step_efl], A
        MOV   A, 2
        ST    [step_path], A
joined: MFS   A, FLAGS
        ST    [step_after], A
        LD    A, [old_features]         ; no more MAP
        MTS   CFG, A
        ST    [step_out], SP
        ST    [step_out+2], FP
        ST    [step_out+4], Y
        ST    [step_out+6], X
        ST    [step_out+10], B
        ST    [step_out+12], C
        ST    [step_out+14], D
        ST    [step_out+16], E
        LD    A, [old_vectors]
        MTS   IVEC, A
        MOV   A, -1
        MTS   CAUSE, A
        LD    SP, [old_stack]
        LD    A, [old_flags]
        MTS   FLAGS, A
        POP   FP
        POP   Y
        POP   X
        RET
step_end:

own_page:                               ; an entry for the page of this address, to be read and written
        SHR   A, 6
        MTS   CYC, A
        SHL   A, 6
        ADD   A, 1
        MTS   CAUSE, A
        RET
