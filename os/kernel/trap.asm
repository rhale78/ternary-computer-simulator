; trap.asm - the assembly part of the kernel: vectors, trap entry and exit, the context switch, and the
; few loops that are worth writing by hand. Everything else is Tern C.
;
; This file must be assembled first: the kernel starts with the vector table.

        .equ  IVEC_CENTRE, -729000  ; slot 0; slots -40..40 fill the first 729 trytes of the kernel
        .equ  BOOT_STACK, -780000

; ---------------------------------------------------------------- vector table: 81 slots of 9 trytes
; The hardware leaves the vector number in CAUSE, so every slot can hold the same jump. -4 has a way of its
; own: a page that is not in the guard is nothing special, and it happens often. So have 34, the math chip, and 35, the binary coprocessor.

        .macro SLOT
        JMP.L trap_entry
        .space 6
        .endm
        .macro SLOTS4
        SLOT
        SLOT
        SLOT
        SLOT
        .endm
        .macro SLOTS9
        SLOT
        SLOT
        SLOT
        SLOT
        SLOT
        SLOT
        SLOT
        SLOT
        SLOT
        .endm

vectors:
        SLOTS9                      ; -40 to -32
        SLOTS9                      ; -31 to -23
        SLOTS9                      ; -22 to -14
        SLOTS9                      ; -13 to -5
        JMP.L page_missing          ; -4
        .space 6
        SLOTS4                      ; -3 to 0
        SLOTS4                      ; 1 to 4
        SLOTS9                      ; 5 to 31
        SLOTS9
        SLOTS9
        SLOT                        ; 32
        SLOT                        ; 33: a system call
        JMP.L math_order            ; 34
        .space 6
        JMP.L binary_order          ; 35
        .space 6
        SLOTS4                      ; 36 to 39
        SLOT                        ; 40

; ---------------------------------------------------------------- start

_start: DI
        MOV   SP, BOOT_STACK
        MOV   A, 30
        OUT   100, A                ; POST code: kernel entered
        MOV   X, bss_start          ; C promises that uninitialised variables are zero
        MOV   Y, kernel_end
        MOV   A, 0
.clear: ST    [X]+, A
        CMP   X, Y
        JLT   .clear
        MOV   A, IVEC_CENTRE
        MTS   IVEC, A
        MFS   A, CFG                ; the page guard; the other features stay as the board has them
        ADD   A, 243
        MTS   CFG, A
        MOV   SP, boot_stack_top    ; this stack becomes the one of the idle process
        CALL  kmain
.stop:  HLT
        JMP   .stop

; ---------------------------------------------------------------- trap entry and exit
; Hardware has done: EPC = return address, EFL = flags, CAUSE = vector, interrupts off, kernel mode, PC = slot.
; Nothing else is saved, and SP may still be the stack of a program. The mode that the trap has interrupted is
; the highest trit of EFL, so -13 and more was a program.

        .equ  SYSTEM_CALL, 33

trap_entry:
        MTS   SCR0, A
        MTS   SCR1, SP
        MFS   A, EFL
        CMP   A, -13                ; flags may be used freely, the old ones are in EFL
        JLT   .kernel
.program:
        LD    SP, [kstack_top]      ; start at the top of its own kernel stack
.kernel:
        MFS   A, SCR1               ; build a struct trapframe, highest field first
        PUSH  A                     ; sp
        PUSH  FP
        PUSH  Y
        PUSH  X
        MFS   A, SCR0
        PUSH  A                     ; a
        PUSH  B
        PUSH  C
        PUSH  D
        PUSH  E
        MFS   A, EPC
        PUSH  A                     ; epc
        MFS   A, EFL
        PUSH  A                     ; efl
        MOV   FP, 0                 ; ends the chain of frames for a debugger

; A system call of a program goes the short way, past trap() in irq.c. Whatever is wrong with it, trap() finds it again and says so.
        CMP   A, -13                ; the kernel makes no system calls
        JLT   .other
        MFS   A, CAUSE
        CMP   A, SYSTEM_CALL
        JNE   .other
        LD    A, [SP+20]            ; its stack pointer must lie in its stack
        LD    X, [stack_low]
        CMP   A, X
        JLT   .other
        LD    X, [stack_high]
        CMP   A, X
        JGT   .other
        LD    A, [SP+2]             ; and the place where it goes on in its memory
        TST   A
        JLT   .other
        LD    A, [SP+12]            ; the number. B to E have not changed since the trap
        EI
        PUSH  E
        PUSH  D
        PUSH  C
        PUSH  B
        PUSH  A
        CALL  syscall               ; int syscall(int number, int b, int c, int d, int e)
        ADD   SP, 10
        DI
        ST    [SP+12], A            ; the result, in the place of A
        LD    A, [need_resched]
        LD    B, [current]
        TST   A
        JNE   .wait
        LD    B, [B+24]             ; killed
        TST   B
        JEQ   trap_exit
.wait:  MOV   A, SP
        PUSH  A
        CALL  before_user           ; void before_user(struct trapframe *frame)
        ADD   SP, 2
        JMP   trap_exit

.other: MOV   A, SP
        MFS   B, CAUSE
        PUSH  B
        PUSH  A
        CALL  trap                  ; void trap(struct trapframe *frame, int cause)
        ADD   SP, 4

trap_exit:                          ; SP points at a struct trapframe; a new process starts here too
        DI
        POP   A
        MTS   EFL, A
        POP   A
        MTS   EPC, A
        POP   E
        POP   D
        POP   C
        POP   B
        LD    A, [SP]
        LD    X, [SP+2]
        LD    Y, [SP+4]
        LD    FP, [SP+6]
        LD    SP, [SP+8]            ; last: back on the stack we came from
        RETI                        ; PC and flags, and with them the interrupt trit

; ---------------------------------------------------------------- the math chip
; INT 34: a program lets U25 calculate. A and B hold the two numbers, C the order for its port COMMAND. Afterwards A has
; the result and C the status; C is 0 when the socket is empty. Everything else stays.
;
; An order whose lower two trits are 0 starts nothing. Then RESULT is still that of another program, and nobody gets it.
;
; Interrupts are off in a trap, so nobody comes between the order and the result. The registers of the chip belong to no
; program, and a switch between programs or threads has nothing to save. The price is that an interrupt may have to
; wait for a division: about 60 cycles, 12 millionths of a second.
;
; A system call by number 33 would save and restore all registers. That takes longer than most calculations.

        .equ  MATH_ORDER, 144       ; ports, see docs/spec/02-machine.md
        .equ  MATH_A, 145
        .equ  MATH_B, 146
        .equ  MATH_RESULT, 147

math_order:
        OUT   MATH_A, A
        OUT   MATH_B, B
        OUT   MATH_ORDER, C
        MSK   A, C, 4               ; the chip has begun; this costs no time
        JEQ   .none
.wait:  IN    C, MATH_ORDER
        TST   C
        JGT   .wait
        IN    A, MATH_RESULT
        RETI
.none:  MOV   C, 0                  ; A is 0 as well
        RETI

; ---------------------------------------------------------------- the binary coprocessor
; INT 35: a program lets U27 calculate, in one trap for the same reasons as above. C is the order.
;
;   1 to 13    with 32 bits. A and B are the lower and the upper half of the first number, D and E those of the second, each
;              from 0 to 65535. Afterwards A and B have the result, and for 7 (times) and 8 (divided by) D and E the upper
;              half of the product or the rest.
;   28 to 40   the same orders, 27 higher, with two whole numbers in A and B. They become two's complement, and the
;              result comes back in A as a whole number.
;
; C is the status, and 0 when there is no such order. A product or a quotient takes about 400 cycles, 80 millionths of a second, and an interrupt may have to wait for that.

        .equ  BIN_ORDER, 135        ; ports, see docs/spec/02-machine.md
        .equ  BIN_NUMBER, 136
        .equ  BIN_SECOND, 137
        .equ  BIN_HALF, 138
        .equ  BIN_SECONDHALF, 139
        .equ  BIN_BYTES, 134

        .macro BIN_WAIT
.wait:  IN    X, BIN_ORDER
        TST   X
        JGT   .wait
        .endm

binary_order:
        MTS   SCR0, X
        CMP   C, 1
        JLT   .none
        BIN_WAIT                    ; for a program that uses the ports by itself: the chip does not listen while it works
        CMP   C, 14
        JGE   .whole
        OUT   BIN_HALF, B
        BIN_WAIT
        OUT   BIN_HALF, A
        BIN_WAIT
        OUT   BIN_SECONDHALF, E
        BIN_WAIT
        OUT   BIN_SECONDHALF, D
        BIN_WAIT
        OUT   BIN_ORDER, C
        BIN_WAIT
        MTS   SCR1, X               ; the status
        CMP   C, 7
        JLT   .result
        CMP   C, 8
        JGT   .result
        MOV   A, 13                 ; the other half of it: exchange, twice
        OUT   BIN_ORDER, A
        BIN_WAIT
        MOV   A, -3                 ; the upper 16 bits as a number, and then the lower ones
        OUT   BIN_ORDER, A
        BIN_WAIT
        IN    E, BIN_NUMBER
        OUT   BIN_ORDER, A
        BIN_WAIT
        IN    D, BIN_NUMBER
        MOV   A, 13
        OUT   BIN_ORDER, A
        BIN_WAIT
.result:
        MOV   A, -3
        OUT   BIN_ORDER, A
        BIN_WAIT
        IN    B, BIN_NUMBER
        OUT   BIN_ORDER, A
        BIN_WAIT
        IN    A, BIN_NUMBER
        MFS   C, SCR1
        MFS   X, SCR0
        RETI
.whole: SUB   C, 27
        CMP   C, 1
        JLT   .none
        CMP   C, 13
        JGT   .none
        OUT   BIN_NUMBER, A
        BIN_WAIT
        OUT   BIN_SECOND, B
        BIN_WAIT
        OUT   BIN_ORDER, C
        BIN_WAIT
        MOV   A, -2                 ; the result as a whole number
        OUT   BIN_ORDER, A
        BIN_WAIT
        MOV   C, X
        IN    A, BIN_NUMBER
        MFS   X, SCR0
        RETI
.none:  MOV   C, 0
        MFS   X, SCR0
        RETI

; int chip_bytes(const char *bytes, int words)     two bytes of each word go into the checksum in U27. Returns 0 when one is no byte.
;
; The chip works for twelve cycles on two bytes. In this time the processor looks whether the next ones are bytes at all.
chip_bytes:
        PUSH  X
        LD    X, [SP+4]
        LD    C, [SP+6]
.next:  LD    A, [X]+
        SHR   B, A, 9
        SHL   D, B, 9
        SUB   D, A
        NEG   D, D
        CMP   D, 0
        JLT   .wrong
        CMP   D, 255
        JGT   .wrong
        CMP   B, 0
        JLT   .wrong
        CMP   B, 255
        JGT   .wrong
.wait:  IN    E, BIN_ORDER
        TST   E
        JGT   .wait
        OUT   BIN_BYTES, A
        DJNZ  C, .next
.last:  IN    E, BIN_ORDER
        TST   E
        JGT   .last
        MOV   A, 1
        POP   X
        RET
.wrong: MOV   A, 0
        POP   X
        RET

; ---------------------------------------------------------------- memory protection
; The guard of the processor holds 27 pages, and a program may use many more. page_owner[] knows them all. When
; the guard refuses a page that it does not know, this brings the page in and has the instruction tried again:
;
;   its own page, one that belongs to everybody (owner 1), video memory    read and write
;   memory of the system, at negative addresses                            read only
;   the code of shared libraries (owner -2)                                read only
;   everything else                                                        nothing: trap() ends the program
;
; A trusted program gets every page. A and B are all this needs. An entry is the page in trits 6 to 17 and the
; right in trit 0. CAUSE has the page there already, and -4 below it: adding 5 makes that a +, adding 4 a 0.
; The processor chooses the place: a page has three, and the groups they stand in take turns. This comes only for a page
; that none of the three holds, so no page is ever there twice.

        .equ  VIDEO_LOW, 2066       ; the pages of video memory
        .equ  VIDEO_COUNT, 243
        .equ  UPPER_PAGE, 3281      ; the pages of the upper RAM
        .equ  UPPER_COUNT, 6561

page_missing:
        MTS   SCR0, A
        MTS   SCR1, B
        MFS   A, CAUSE
        SHR   A, 6                  ; the number of the page
        TST   A
        JLE   .system
        CMP   A, 1093
        JGT   .high
        LDT   A, [A+page_owner]
.owner: CMP   A, 1
        JEQ   .write
        LD    B, [running_pid]
        CMP   A, B
        JNE   .others
.write: MFS   A, CAUSE
        ADD   A, 5
.enter: MTS   CAUSE, A
        MFS   A, SCR0
        MFS   B, SCR1
        RETI
.high:  SUB   A, VIDEO_LOW
        JLT   .trusted
        CMP   A, VIDEO_COUNT
        JLT   .write
        SUB   A, UPPER_PAGE - VIDEO_LOW
        JLT   .trusted
        CMP   A, UPPER_COUNT
        JGE   .trusted
        LDT   A, [A+page_owner+1094]    ; their owners stand behind those of the RAM, see OWNER_AT in kernel.h
        JMP   .owner
.others:
        MFS   B, EFL
        CMP   B, 13
        JLE   .write                ; trusted
        CMP   A, -2                 ; LIBRARY
        JNE   .refuse
        MFS   A, CAUSE
        ADD   A, 4
        JMP   .enter
.trusted:
        MFS   A, EFL
        CMP   A, 13
        JLE   .write
.refuse:
        MFS   A, SCR0
        MFS   B, SCR1
        JMP.L trap_entry
.system:
        MFS   B, EFL
        CMP   B, 13
        JLE   .write
        TST   A
        JEQ   .refuse               ; around address 0: a pointer that points nowhere
        MFS   A, CAUSE
        ADD   A, 4
        JMP   .enter

; int is_memory(int address): is there memory? Where there is none, the machine reads 0 and forgets what is written. In
; assembly, because a compiler may believe that it knows what it has just stored.
is_memory:
        LD    E, [SP+2]
        LD    B, [E]
        MOV   A, 123456789
        ST    [E], A
        LD    A, [E]
        ST    [E], B
        SUB   A, 123456789
        JEQ   .there
        MOV   A, 0
        RET
.there: MOV   A, 1
        RET

; void guard_clear(void): the guard forgets everything. Whoever takes a page away from a program calls this.
guard_clear:
        MOV   A, -1
        MTS   CAUSE, A
        RET

; ---------------------------------------------------------------- context switch
; void context_switch(int *save_sp, int new_sp)
; The caller expects X, Y, FP and SP to survive a call, so those are all that must be kept. Everything
; of the old process stays on its stack; changing SP changes the process.

context_switch:
        LD    A, [SP+2]
        LD    B, [SP+4]
        PUSH  FP
        PUSH  X
        PUSH  Y
        ST    [A], SP
        MOV   SP, B
        POP   Y
        POP   X
        POP   FP
        RET

; A kernel process begins here the first time it is switched to; X holds its C function.
kthread_entry:
        EI
        CALL  [X]
.stop:  HLT
        JMP   .stop

; ---------------------------------------------------------------- interrupt switch
; int irq_off(void)       turns interrupts off and returns the old flags
; void irq_restore(int f) puts the flags back

; int same_name(char *a, char *b): compares two names of at most NAMELEN characters without regard to case.
        .equ  NAMELEN, 16

same_name:
        LD    B, [SP+2]
        LD    D, [SP+4]
        MOV   C, NAMELEN
.next:  LDT   A, [B]+
        LDT   E, [D]+
        CMP   A, E
        JNE   .look
        TST   A
        JEQ   .same
.goes:  DJNZ  C, .next
.same:  MOV   A, 1
        RET
.look:  CMP   A, 'a'
        JLT   .a
        CMP   A, 'z'
        JGT   .a
        SUB   A, 32
.a:     CMP   E, 'a'
        JLT   .b
        CMP   E, 'z'
        JGT   .b
        SUB   E, 32
.b:     CMP   A, E
        JEQ   .goes
        MOV   A, 0
        RET

irq_off:
        MFS   A, FLAGS
        DI
        RET
irq_restore:
        LD    A, [SP+2]
        MTS   FLAGS, A
        RET
irq_on: EI
        RET

; void cpu_idle(void): called with interrupts off. EI and HLT are two instructions, and an interrupt can
; slip in between them. trap() looks for EPC = idle_hlt and steps over the HLT, so no wake-up is lost.
cpu_idle:
        EI
idle_hlt:
        HLT
        DI
        RET

; void flush_caches(void)
flush_caches:
        MFS   A, CFG
        ADD   A, 6561
        MTS   CFG, A
        RET

; void halt_forever(void)
halt_forever:
        DI
        HLT
        JMP   halt_forever

; ---------------------------------------------------------------- block moves
; void kcopy(void *to, void *from, int n): n trytes, overlapping blocks allowed.
; A word read and written costs six cycles on the bus, and nothing can change that. The rest can be saved:
; a register that is stored right after its load makes the pipeline wait, so four are loaded before the first
; one is stored, and 16 words per round keep the loop itself cheap.
;
; From MOVER_COPY trytes on the block mover U19 does it: about 2.4 cycles a tryte, against 3.2 here. It wins from
; 90 trytes. (Until 2026-12-31 the limits were 729 trytes and 1458 words, because it emptied the caches.) Who finds it busy
; copies with the processor: whoever gave the order is waiting underneath or asleep, see block.c.

        .equ  MOVER, -9             ; its ports, see docs/spec/02-machine.md: control and status ...
        .equ  MOVER_FROM, -8
        .equ  MOVER_TO, -7
        .equ  MOVER_COUNT, -6
        .equ  MOVER_VALUE, -10
        .equ  MOVER_COPY, 162       ; trytes, see docs/os/kernel.md
        .equ  MOVER_FILL, 243       ; words: a fill saves only 0.4 cycles a tryte, and wins from 150

        .macro UP4
        LD    A, [X]+
        LD    C, [X]+
        LD    D, [X]+
        LD    E, [X]+
        ST    [Y]+, A
        ST    [Y]+, C
        ST    [Y]+, D
        ST    [Y]+, E
        .endm
        .macro DOWN4
        LD    A, -[X]
        LD    C, -[X]
        LD    D, -[X]
        LD    E, -[X]
        ST    -[Y], A
        ST    -[Y], C
        ST    -[Y], D
        ST    -[Y], E
        .endm

kcopy:  PUSH  X
        PUSH  Y
        LD    Y, [SP+6]
        LD    X, [SP+8]
        LD    B, [SP+10]
        CMP   B, MOVER_COPY
        JLT   .self
        MOV   C, 1                  ; copy upwards
        CMP   Y, X
        JLE   .order
        MOV   C, -1                 ; downwards, from behind the end
        ADD   X, B
        ADD   Y, B
.order: MFS   D, FLAGS
        DI
        IN    A, MOVER
        CMP   A, 0
        JGT   .busy
        LDT   A, [answer_waits]     ; block_find() has not read yet what the chip has found
        CMP   A, 0
        JGT   .busy
        OUT   MOVER_FROM, X
        OUT   MOVER_TO, Y
        OUT   MOVER_COUNT, B
        OUT   MOVER, C
        MTS   FLAGS, D
.wait:  IN    A, MOVER
        CMP   A, 0
        JGT   .wait
        JMP   .done
.busy:  MTS   FLAGS, D
        LD    Y, [SP+6]
        LD    X, [SP+8]
.self:  CMP   Y, X
        JGT   .down                 ; moving up in memory: start at the end
        SUB   B, 32
        JLT   .uprest
.up16:  UP4
        UP4
        UP4
        UP4
        SUB   B, 32
        JGE   .up16
.uprest:
        ADD   B, 32
.up1:   CMP   B, 2
        JLT   .uplast
        LD    A, [X]+
        ST    [Y]+, A
        SUB   B, 2
        JMP   .up1
.uplast:
        CMP   B, 1
        JLT   .done
        LDT   A, [X]
        STT   [Y], A
        JMP   .done

.down:  ADD   X, B
        ADD   Y, B
        SUB   B, 32
        JLT   .downrest
.down16:
        DOWN4
        DOWN4
        DOWN4
        DOWN4
        SUB   B, 32
        JGE   .down16
.downrest:
        ADD   B, 32
.down1: CMP   B, 2
        JLT   .downlast
        LD    A, -[X]
        ST    -[Y], A
        SUB   B, 2
        JMP   .down1
.downlast:
        CMP   B, 1
        JLT   .done
        LDT   A, -[X]
        STT   -[Y], A
.done:  POP   Y
        POP   X
        RET

; void kfill(void *to, int word, int words)
kfill:  PUSH  Y
        LD    Y, [SP+4]
        LD    A, [SP+6]
        LD    B, [SP+8]
        CMP   B, MOVER_FILL
        JLT   .nine
        SHL   D, A, 9               ; the block mover fills with one tryte: are both halves the same?
        SHR   D, D, 9
        MUL   D, D, 19684
        CMP   D, A
        JNE   .nine
        MFS   D, FLAGS
        DI
        IN    C, MOVER
        CMP   C, 0
        JGT   .busy
        LDT   C, [answer_waits]
        CMP   C, 0
        JGT   .busy
        ADD   B, B
        MOV   C, 4                  ; fill upwards
        OUT   MOVER_VALUE, A
        OUT   MOVER_TO, Y
        OUT   MOVER_COUNT, B
        OUT   MOVER, C
        MTS   FLAGS, D
.wait:  IN    A, MOVER
        CMP   A, 0
        JGT   .wait
        JMP   .done
.busy:  MTS   FLAGS, D
.nine:  CMP   B, 9
        JLT   .one
        ST    [Y]+, A
        ST    [Y]+, A
        ST    [Y]+, A
        ST    [Y]+, A
        ST    [Y]+, A
        ST    [Y]+, A
        ST    [Y]+, A
        ST    [Y]+, A
        ST    [Y]+, A
        SUB   B, 9
        JMP   .nine
.one:   CMP   B, 1
        JLT   .done
        ST    [Y]+, A
        SUB   B, 1
        JMP   .one
.done:  POP   Y
        RET

; int put_run(int cell, char *text, int n, int attr)
; Writes printable characters into text cells until n are done or a control character (below 32) comes.
; Returns how many were written. This is the inner loop of all console output. A cell is one word, so the
; attribute is shifted into the high tryte once, and each character is added to it.
put_run:
        PUSH  X
        PUSH  Y
        LD    Y, [SP+6]
        LD    X, [SP+8]
        LD    B, [SP+10]
        LD    C, [SP+12]
        SHL   C, 9
        CMP   B, 1
        JLT   .stop
.next:  LDT   A, [X]+
        CMP   A, 32
        JLT   .back
        ADD   A, C
        ST    [Y]+, A
        DJNZ  B, .next
        JMP   .stop
.back:  SUB   X, 1                  ; the control character is not ours
.stop:  LD    B, [SP+8]
        MOV   A, X
        SUB   A, B
        POP   Y
        POP   X
        RET

; ---------------------------------------------------------------- storage

        .bss
bss_start:
        .space 2187
boot_stack_top:
        .text
