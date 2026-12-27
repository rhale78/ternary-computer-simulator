; Four porters carry ten sectors, and the program looks at the clock
; A sector is 729 trytes. The first two porters move them inside the memory, the
; other two from one place on the disk to another. While a chip works, the
; program counts as fast as it can: that is what it could do for you meanwhile.
        .equ SECTORS, 10
        .equ TRYTES, SECTORS * 729
        .equ FROM, 100000               ; in the memory
        .equ TO, 120000
        .equ DISK_FROM, 1000            ; on the disk
        .equ DISK_TO, 1100

        .equ MOVER, -9                  ; U19: + while it works, then 0
        .equ DISK, 54                   ; U12: 1 reads, 2 writes, 3 copies
        .equ DISK_STATUS, 58
        .equ SCREEN, 1594323
        .equ WHITE, 19683 * (13 + 27 * -13)
        .equ LINE, 160                  ; trytes in a line of the screen

_start:
        MOV   X, SCREEN
        MOV   A, ' ' + WHITE
        MOV   B, 80 * 25
clear:  ST    [X]+, A
        DJNZ  B, clear
        MOV   X, titles
        MOV   Y, SCREEN + 2 * LINE + 4
        CALL  write

; --- 1. The program carries every word itself --------------------------------------
        MFS   D, CYC
        MOV   X, FROM
        MOV   Y, TO
        MOV   B, TRYTES / 6
word:   LD    A, [X]+                   ; three words in each round
        ST    [Y]+, A
        LD    A, [X]+
        ST    [Y]+, A
        LD    A, [X]+
        ST    [Y]+, A
        DJNZ  B, word
        MOV   E, 0                      ; no time for anything else
        MOV   X, by_program
        MOV   Y, SCREEN + 4 * LINE + 4
        CALL  report

; --- 2. The block mover U19 does it ------------------------------------------------
        MFS   D, CYC
        MOV   E, 0
        MOV   A, FROM
        OUT   MOVER + 1, A
        MOV   A, TO
        OUT   MOVER + 2, A
        MOV   A, TRYTES
        OUT   MOVER + 3, A
        MOV   A, 1
        OUT   MOVER, A
count2: ADD   E, 1
        IN    A, MOVER
        CMP   A, 0
        JGT   count2
        MOV   X, by_mover
        MOV   Y, SCREEN + 5 * LINE + 4
        CALL  report

; --- 3. The disk controller U12 reads into the memory and writes back ---------------
        MFS   D, CYC
        MOV   E, 0
        MOV   B, DISK_FROM
        MOV   C, FROM
        MOV   A, 1
        CALL  disk
        MOV   B, DISK_TO
        MOV   C, FROM
        MOV   A, 2
        CALL  disk
        MOV   X, by_memory
        MOV   Y, SCREEN + 7 * LINE + 4
        CALL  report

; --- 4. U12 copies on the disk, and the memory never sees it ------------------------
        MFS   D, CYC
        MOV   E, 0
        MOV   B, DISK_FROM
        MOV   C, DISK_TO
        MOV   A, 3
        CALL  disk
        MOV   X, by_disk
        MOV   Y, SCREEN + 8 * LINE + 4
        CALL  report
        HLT

; Order A for the disk: from sector B, to or from C. Counts in E until it is done
disk:   OUT   DISK + 1, B
        OUT   DISK + 2, C
        MOV   B, SECTORS
        OUT   DISK + 3, B
        OUT   DISK, A
count:  ADD   E, 1
        IN    A, DISK_STATUS
        CMP   A, 0
        JGT   count
        RET

; A line of the table: text X at Y, the cycles since D, the count E, and E in 1,000 cycles
report: MFS   B, CYC
        SUB   B, D
        CALL  write
        MOV   A, B
        ADD   Y, 2 * 8                  ; numbers are written from right to left
        CALL  number
        MOV   A, E
        ADD   Y, 2 * 12
        CALL  number
        MOV   A, 1000
        MUL   A, E
        DIV   A, B
        ADD   Y, 2 * 12
        CALL  number
        RET

; Text X at Y; Y stands behind it afterwards
write:  LDT   A, [X]+
        CMP   A, 0
        RETEQ
        STT   [Y], A
        ADD   Y, 2
        JMP   write

; The number A so that it ends at Y
number: PUSH  Y
digit:  MOD   C, A, 10
        ADD   C, '0'
        SUB   Y, 2                      ; the colour is there already
        STT   [Y], C
        DIV   A, 10
        CMP   A, 0
        JNE   digit
        POP   Y
        RET

titles:         .asciz "7,290 trytes                 cycles     counted  in 1,000 cycles"
by_program:     .asciz "memory: the program         "
by_mover:       .asciz "memory: the block mover     "
by_memory:      .asciz "disk: through the memory    "
by_disk:        .asciz "disk: the disk by itself    "
