; bios.asm - the ROM of the TERN-1: 19,683 trytes around address -1,594,323.
;
; After reset the processor starts at the centre of the ROM with empty registers and interrupts off.
; The BIOS checks the machine, shows what it found, loads sector 0 of the disk and jumps to it.
; It reports how far it got on the POST port, so a dead machine still says why:
;
;    1 processor   2 first memory   3 screen   4 all memory   5 disk   6 boot sector   7 jump to it
;
; A negative code is the test that failed. TernDOS never calls back into the BIOS.
;
; Before it starts TernDOS it looks at the keyboard and the settings: Esc is the start menu, F2 the page of settings. Programs in
; C:\BOOT run without a system, with the services of INT 16. That part is written in C, see rom.h.

        .equ  VRAM, 1594323
        .equ  ROW, 160                  ; trytes in one row of the screen
        .equ  STACK, -780000            ; grows down from here
        .equ  BOOT, -790000             ; sector 0 goes here
        .equ  RAM_LOW, -797161
        .equ  SECTOR, 729
        .equ  BLOCKS, 2187              ; 2187 * 729 = 1,594,323 trytes of memory
        .equ  UPPER_LOW, 2391485        ; the upper RAM, which a smaller machine does not have
        .equ  ALL_BLOCKS, 8748          ; with its 6561 blocks: 6,377,292 trytes

        .equ  KEY_DATA, 27
        .equ  KEY_STATUS, 28
        .equ  VIDEO_MODE, 45
        .equ  VIDEO_START, 46
        .equ  CURSOR_SHAPE, 48
        .equ  DISK_SIZE, 53
        .equ  DISK_COMMAND, 54
        .equ  DISK_SECTOR, 55
        .equ  DISK_ADDRESS, 56
        .equ  DISK_COUNT, 57
        .equ  DISK_STATUS, 58
        .equ  POST, 100
        .equ  CLOCK_KHZ, 103

; attributes: foreground + 27 * background, black is -13
        .equ  PLAIN, 0 - 351
        .equ  BRIGHT, 13 - 351
        .equ  TITLE, 4 - 351            ; light cyan
        .equ  GOOD, -7 - 351            ; green
        .equ  AMBER, 8 - 351
        .equ  ALARM, 13 - 108           ; white on dark red

        .equ  VARS, -797000             ; struct vars of rom.h
        .equ  VARS_SIZE, 999            ; up to the next part; all of it begins as 0

; ---------------------------------------------------------------- vectors
; The reset address is the centre of the ROM. Below it are the part in C, which the builder puts in front of this file, and this table.
; IVEC is a multiple of 729, and a vector n lies at IVEC + 9n: from -22 to 40.

        .equ  VECTORS, -1595052         ; the centre - 729
        .org  VECTORS - 198
        .macro fault n
        JMP.L broken
        .space 6
        .endm
        .macro faults
        fault 0
        fault 0
        fault 0
        fault 0
        fault 0
        fault 0
        fault 0
        fault 0
        .endm
        faults                          ; -22 to -15: chips and system
        faults                          ; -14 to -7
        faults                          ; -6 to 1
        faults                          ; 2 to 9
        fault 0                         ; 10
        fault 0
        fault 0
        fault 0
        fault 0
        fault 0                         ; 15
        JMP.L service                   ; 16: the services of the BIOS
        .space 6
        faults                          ; 17 to 24
        faults                          ; 25 to 32
        JMP.L dos                       ; 33: the calls of TernDOS that simple programs need
        .space 6
        faults                          ; 34 to 41

; The arguments of a service stand in registers, as with TernDOS, and A has the answer. Everything else stays.
service:
        PUSH  E
        PUSH  D
        PUSH  C
        PUSH  B
        PUSH  A
        CALL  bios_service
        JMP   served
dos:    PUSH  E
        PUSH  D
        PUSH  C
        PUSH  B
        PUSH  A
        CALL  bios_dos
served: ADD   SP, 2
        POP   B
        POP   C
        POP   D
        POP   E
        RETI

; Something went wrong. The registers are kept for the monitor.
broken: ST    [VARS], A
        ST    [VARS + 2], B
        ST    [VARS + 4], C
        ST    [VARS + 6], D
        ST    [VARS + 8], E
        ST    [VARS + 10], X
        ST    [VARS + 12], Y
        ST    [VARS + 14], FP
        ST    [VARS + 16], SP
        MFS   A, EPC
        ST    [VARS + 18], A
        MFS   A, CAUSE
        MSK   A, A, 40                  ; only its low 4 trits are the vector
        ST    [VARS + 20], A
        MOV   A, 1
        ST    [VARS + 22], A
        JMP   rom_again

; An empty stack, and the menu. Programs and mistakes come here. When it returns, TernDOS starts.
rom_again:
        DI
        MOV   SP, STACK
        MOV   A, VECTORS
        MTS   IVEC, A
        CALL  rom_menu
        JMP.L start_system

rom_picture:                            ; X, Y and FP belong to the one who calls
        PUSH  X
        PUSH  Y
        CALL  draw_logo
        CALL  draw_colours
        POP   Y
        POP   X
        RET

rom_cycles:
        MFS   A, CYC
        RET

rom_flush:
        MFS   A, CFG                    ; + in trit 8 empties the caches
        ADD   A, 6561
        MTS   CFG, A
        RET

rom_call:                               ; int rom_call(int address). X, Y and FP come back as they were
        LD    A, [SP+2]
        PUSH  X
        PUSH  Y
        PUSH  FP
        CALL  [A]
        POP   FP
        POP   Y
        POP   X
        RET

rom_start:                              ; int rom_start(int entry, int stack, int argc, int argv)
        LD    C, [SP+2]
        LD    D, [SP+4]
        LD    A, [SP+6]
        LD    B, [SP+8]
        MOV   SP, D
        MOV   X, 0
        MOV   Y, 0
        MOV   FP, 0
        JMP   [C]

        .org  -1594323                  ; the centre: here the processor begins

; ---------------------------------------------------------------- 1: the processor

_start: DI
        MOV   A, 1
        OUT   POST, A
        MOV   A, 193710244              ; the largest word: every trit is +
        ADD   A, 1                      ; one more must carry and wrap to the smallest
        JCC   cpu_bad
        CMP   A, -193710244
        JNE   cpu_bad
        MOV   B, A
        NEG   B, B
        ADD   A, B                      ; a number and its trits inverted cancel out
        JNE   cpu_bad
        MOV   A, 12345
        MUL   A, 678
        DIV   A, 678
        CMP   A, 12345
        JEQ   first_memory
cpu_bad:
        MOV   A, -1
        JMP   dead

; ---------------------------------------------------------------- 2: enough memory for a stack

first_memory:
        MOV   A, 2
        OUT   POST, A
        MOV   A, 0t1T0101T0
        ST    [STACK - 2], A
        LD    B, [STACK - 2]
        CMP   A, B
        JEQ   screen
        MOV   A, -2
dead:   OUT   POST, A                   ; nothing works well enough to say more
.stop:  HLT
        JMP   .stop

; ---------------------------------------------------------------- 3: the screen

screen: MOV   SP, STACK
        MOV   A, 3
        OUT   POST, A
        MOV   A, 0
        OUT   VIDEO_MODE, A
        OUT   VIDEO_START, A
        MOV   A, -1
        OUT   CURSOR_SHAPE, A
        CALL  clear_screen
        MOV   X, VARS                   ; what the C part of the ROM knows begins as 0
        MOV   B, VARS_SIZE
        MOV   A, 0
.zero:  STT   [X]+, A
        DJNZ  B, .zero
        CALL  read_settings             ; the test of the memory can be a short one
        CALL  draw_logo
        CALL  draw_colours

        MOV   Y, VRAM + 13 * ROW + 26
        MOV   X, t_cpu
        CALL  label
        IN    A, CLOCK_KHZ
        MOV   C, BRIGHT
        CALL  count
        MOV   X, t_khz
        MOV   C, PLAIN
        CALL  print

; ---------------------------------------------------------------- 4: memory
; One word in each block of 729 trytes gets a pattern and then its inverse. What was there is put back,
; so the test may walk over its own stack.

        MOV   A, 4
        OUT   POST, A
        MOV   Y, VRAM + 15 * ROW + 26
        MOV   X, t_memory
        CALL  label
        CALL  is_short_test
        TST   A
        JNE   short_test
        MOV   X, RAM_LOW
        MOV   E, 0                      ; blocks done
memory: CALL  test_word
        JNE   memory_bad
        ADD   X, SECTOR
        ADD   E, 1
        MOV   A, E
        MOD   A, 27
        JNE   memory                    ; show the count 81 times
        CALL  show_memory
        MOV   A, 8
        CALL  pause
        CMP   E, BLOCKS
        JLT   memory

; The upper RAM. Where there is no memory, the machine forgets what is written and reads 0. The blocks here are one tryte
; shorter, so that the words come from all three chips in turn.
        MOV   X, UPPER_LOW
        CALL  test_word
        JNE   memory_good
upper:  CALL  test_word
        JNE   memory_bad
        ADD   X, SECTOR - 1
        ADD   E, 1
        MOV   A, E
        MOD   A, 729
        JNE   upper                     ; show the count 9 times
        PUSH  X
        CALL  show_memory
        POP   X
        CMP   E, ALL_BLOCKS
        JLT   upper

        JMP   memory_good

short_test:                             ; only: is the upper RAM there?
        MOV   E, BLOCKS
        MOV   X, UPPER_LOW
        CALL  test_word
        JNE   .shown
        MOV   E, ALL_BLOCKS
.shown: CALL  show_memory

memory_good:
        MOV   Y, VRAM + 15 * ROW + 90
        MOV   X, t_ok
        MOV   C, GOOD
        CALL  print
        JMP   check_disk

memory_bad:
        MOV   A, -4
        OUT   POST, A
        MOV   Y, VRAM + 15 * ROW + 90
        MOV   X, t_bad_memory
        MOV   C, ALARM
        CALL  print
.stop:  HLT
        JMP   .stop

; ---------------------------------------------------------------- 5: the disk

check_disk:
        MOV   A, 5
        OUT   POST, A
        MOV   Y, VRAM + 17 * ROW + 26
        MOV   X, t_disk
        CALL  label
        IN    A, DISK_STATUS
        CMP   A, -2
        JEQ   no_disk
        IN    A, DISK_SIZE
        MOV   C, BRIGHT
        CALL  count
        MOV   X, t_sectors
        MOV   C, PLAIN
        CALL  print
        MOV   Y, VRAM + 23 * ROW + 26
        MOV   X, t_keys
        MOV   C, PLAIN
        CALL  print
        CALL  ready_tone
        MOV   A, 500                    ; time to read the screen, and to press a key
        CALL  pause
        JMP.L rom_again                 ; F2, Esc and the settings. Comes back to start_system

; ---------------------------------------------------------------- 6: the boot sector

start_system:
        IN    A, DISK_STATUS
        CMP   A, -2
        JEQ   no_disk
        MOV   A, 6
        OUT   POST, A
        MOV   A, 0
        OUT   DISK_SECTOR, A
        MOV   A, BOOT
        OUT   DISK_ADDRESS, A
        MOV   A, 1
        OUT   DISK_COUNT, A
        OUT   DISK_COMMAND, A
.wait:  IN    A, DISK_STATUS
        TST   A
        BR3   .failed, .wait            ; - failed, 0 falls through, + still busy
        LDT   A, [BOOT + 9]             ; the signature "TF"
        CMP   A, 'T'
        JNE   .nosystem
        LDT   A, [BOOT + 10]
        CMP   A, 'F'
        JNE   .nosystem
        LDT   A, [BOOT]                 ; a disk without boot code starts with a zero
        TST   A
        JEQ   .nosystem
        MFS   A, CFG                    ; + in trit 8 empties the instruction cache
        ADD   A, 6561
        MTS   CFG, A
        MOV   A, 0                      ; the system finds the machine as after a reset
        MTS   IVEC, A
        MOV   A, 7
        OUT   POST, A
        JMP.L BOOT

.failed:
        MOV   X, t_unreadable
        JMP   complain
.nosystem:
        MOV   X, t_no_system
        JMP   complain
no_disk:
        MOV   X, t_no_disk

; Shows the message at X and tries again after a key.
complain:
        MOV   A, -5
        OUT   POST, A
        MOV   Y, VRAM + 20 * ROW + 26
        MOV   C, ALARM
        CALL  print
        MOV   Y, VRAM + 22 * ROW + 26
        MOV   X, t_retry
        MOV   C, PLAIN
        CALL  print
        CALL  rom_any_key               ; 1: F2 or Esc
        TST   A
        JNE   to_menu
        MOV   Y, VRAM + 17 * ROW
        MOV   B, 6 * 80
        CALL  blank
        CALL  read_settings             ; perhaps there is another disk now
        JMP.L check_disk

to_menu:
        JMP.L rom_again

; ================================================================ subroutines
; Y is the next cell on the screen, C the attribute. A and B may be changed by all of them.

; Clears the whole screen.
clear_screen:
        MOV   Y, VRAM
        MOV   B, 2000
; Clears B cells from Y on.
blank:  MOV   A, 32 + 19683 * (-13 - 351)       ; a space, black on black
.next:  ST    [Y]+, A
        DJNZ  B, .next
        RET

; Prints the string at X.
print:  LDT   A, [X]+
        TST   A
        RETEQ
        STT   [Y]+, A
        STT   [Y]+, C
        JMP   print

; Prints a label in title colour and moves Y to the column of the values.
label:  PUSH  Y
        MOV   C, TITLE
        CALL  print
        POP   Y
        ADD   Y, 32
        RET

; Prints A (not negative) with a comma after every three digits.
count:  PUSH  X
        PUSH  D
        MOV   X, 0                      ; characters on the stack
        MOV   D, 3                      ; digits until the next comma
.digit: MOV   B, A
        MOD   B, 10
        ADD   B, '0'
        PUSH  B
        ADD   X, 1
        DIV   A, 10
        JEQ   .write
        DJNZ  D, .digit
        MOV   B, ','
        PUSH  B
        ADD   X, 1
        MOV   D, 3
        JMP   .digit
.write: POP   A
        STT   [Y]+, A
        STT   [Y]+, C
        DJNZ  X, .write
        POP   D
        POP   X
        RET

; Writes a pattern and its inverse to the word at X and puts back what was there. The flags say "equal" if it held both.
test_word:
        LD    D, [X]
        MOV   A, 0t1T0101T01T0101T01
        ST    [X], A
        LD    B, [X]
        CMP   A, B
        RETNE
        NEG   A, A
        ST    [X], A
        LD    B, [X]
        ST    [X], D
        CMP   A, B
        RET

; Shows the memory tested so far: E blocks.
show_memory:
        MOV   Y, VRAM + 15 * ROW + 58
        MOV   A, E
        MUL   A, SECTOR
        MOV   C, BRIGHT
        CALL  count
        MOV   X, t_trytes
        MOV   C, PLAIN
        CALL  print
        MOV   A, E                      ; X was used for the text: work out the address again
        MUL   A, SECTOR
        ADD   A, RAM_LOW
        MOV   X, A
        RET

; Waits A milliseconds by the cycle counter. On a machine slower than 1 MHz it does not wait at all.
pause:  IN    B, CLOCK_KHZ
        CMP   B, 1000
        RETLT
        MUL   A, B
        MFS   B, CYC
        ADD   A, B                      ; the end; it may wrap around, and so may the counter
.wait:  MFS   B, CYC
        SUB   B, A
        TST   B
        JLT   .wait
        RET

; The machine name in large letters. The picture holds # and spaces, five rows of 41.
draw_logo:
        MOV   X, logo
        MOV   Y, VRAM + 4 * ROW + 38
        MOV   E, logo_colours
        MOV   D, 5
.row:   LDT   C, [E]+
        MOV   B, 41
.cell:  LDT   A, [X]+
        CMP   A, '#'
        JNE   .skip
        MOV   A, 0x2588                 ; a full block
        STT   [Y], A
        STT   [Y+1], C
.skip:  ADD   Y, 2
        DJNZ  B, .cell
        ADD   Y, ROW - 82
        DJNZ  D, .row
        RET

; All 27 colours in a strip: every value that three trits can take, from --- to +++.
draw_colours:
        MOV   Y, VRAM + 10 * ROW + 26
        MOV   C, -13 - 351
        MOV   D, 27
        MOV   A, 0x2584                 ; the lower half of a cell
.next:  STT   [Y]+, A
        STT   [Y]+, C
        STT   [Y]+, A
        STT   [Y]+, C
        ADD   C, 1
        DJNZ  D, .next
        RET

; ================================================================ texts

        .data
logo:   .tryte "#####  #####  ####   #   #         ##    "
        .tryte "  #    #      #   #  ##  #          #    "
        .tryte "  #    ####   ####   # # #  ####    #    "
        .tryte "  #    #      #  #   #  ##          #    "
        .tryte "  #    #####  #   #  #   #         ###   "
logo_colours:                           ; white, light cyan, cyan, azure, blue
        .tryte 13 - 351, 4 - 351, -5 - 351, -8 - 351, -11 - 351

t_cpu:          .asciz "Processor"
t_khz:          .asciz " kHz, T18, 18 balanced trits"
t_memory:       .asciz "Memory"
t_trytes:       .asciz " trytes"
t_ok:           .asciz "  OK    "
t_bad_memory:   .asciz " does not hold its value "
t_disk:         .asciz "Drive C:"
t_sectors:      .asciz " sectors"
t_no_disk:      .asciz " There is no disk in the drive. "
t_no_system:    .asciz " This disk holds no system. "
t_unreadable:   .asciz " The disk cannot be read. "
t_retry:        .asciz "Change the disk, then press a key to try again."
t_keys:         .asciz "F2 settings   Esc start menu"
