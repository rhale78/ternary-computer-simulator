; boot.asm - sector 0 of the disk. The BIOS loads these 729 trytes to -790,000 and jumps to the first one.
; The parameter block in the middle is filled in by the program that formats the disk. This code only
; reads it: which sectors hold the kernel, where they go in memory, and where the kernel starts.

        .equ  DISK_COMMAND, 54
        .equ  DISK_SECTOR, 55
        .equ  DISK_ADDRESS, 56
        .equ  DISK_COUNT, 57
        .equ  DISK_STATUS, 58
        .equ  POST, 100

boot:   JMP.L begin                 ; 3 trytes, hop over the parameter block
        .space 6

; The parameter block, at offset 9. docs/spec/04-os.md has the full table.
bpb:    .tryte "TF"                 ; offset 9: signature
        .word 1                     ; 11 version
        .word 0                     ; 13 total sectors
        .word 0, 0                  ; 15 first FAT sector, FAT sectors
        .word 0, 0                  ; 19 root directory, first data sector
kfirst: .word 0                     ; 23 first kernel sector
kcount: .word 0                     ; 25 kernel sectors in use
kload:  .word 0                     ; 27 load address
kentry: .word 0                     ; 29 entry address
        .space 16                   ; 31 volume label

begin:  MOV   A, 20
        OUT   POST, A
        LD    A, [kcount]
        TST   A
        JEQ   nokernel              ; formatted, but no system was installed

        LD    A, [kfirst]           ; one transfer brings in the whole kernel
        OUT   DISK_SECTOR, A
        LD    A, [kload]
        OUT   DISK_ADDRESS, A
        LD    A, [kcount]
        OUT   DISK_COUNT, A
        MOV   A, 1
        OUT   DISK_COMMAND, A

wait:   IN    A, DISK_STATUS        ; + busy, 0 ready, - failed: one trit says it all
        TST   A
        BR3   failed, wait
        MFS   A, CFG                ; new code in memory: drop anything the caches still hold
        ADD   A, 6561
        MTS   CFG, A
        MOV   A, 21
        OUT   POST, A
        LD    B, [kentry]
        JMP   [B]

nokernel:
        MOV   X, text1
        JMP   show
failed: MOV   X, text2
show:   MOV   Y, 1594323 + 3520     ; row 22 of the text screen
        MOV   B, 13 - 27 * 4        ; white on dark red
.next:  LDT   A, [X]+
        TST   A
        JEQ   .stop
        STT   [Y]+, A
        STT   [Y]+, B
        JMP   .next
.stop:  HLT                         ; interrupts are off, so this is the end
        JMP   .stop

text1:  .asciz " This disk holds no system. "
text2:  .asciz " The system could not be read from the disk. "
