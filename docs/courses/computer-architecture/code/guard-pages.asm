; A program in mode + (ordinary) loads from four pages in turn, 10 rounds. It has no entry for any of them.
; Each refused load traps (vector -4); the handler grants the page and RETI repeats the load.
; The four pages 41, 50, 59 and 68 differ by 9, so they all belong to ONE set of three entries of the guard.
; E counts the traps. Delete the last LD of the loop to use three pages only.
        .equ IVEC_AT, 2916              ; 4 * 729

        .org  IVEC_AT - 9 * 4           ; vector -4: no entry for the page
        JMP   h4
        .org  IVEC_AT - 9 * 3           ; vector -3: forbidden instruction (the HLT at the end)
        JMP   h3

        .org  3100
_start: MOV   SP, 1000
        MOV   A, IVEC_AT
        MTS   IVEC, A
        MOV   E, 0                      ; trap counter
        MOV   A, 364                    ; all five features and GUARD
        MTS   CFG, A
        MOV   A, 27
        MTS   FLAGS, A                  ; mode + from here on
        MOV   C, 10
round:  LD    B, [29889]                ; page 41
        LD    B, [36450]                ; page 50
        LD    B, [43011]                ; page 59
        LD    B, [49572]                ; page 68
        DJNZ  C, round
        HLT                             ; forbidden in mode +: trap -3

h4:     ADD   E, E, 1
        MFS   A, CAUSE                  ; 729 * page - 4
        ADD   A, A, 4 + 1               ; 729 * page + 1: right + (read and write)
        MTS   CAUSE, A                  ; an entry for the page
        RETI                            ; the load is done again

h3:     HLT
