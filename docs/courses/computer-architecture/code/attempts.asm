; One attempt by an ordinary program (mode +). Change the line after "try:" and run.
; Page 40 (addresses 28796 to 29524) is granted read only (right 0). Nothing else is granted.
; The handler (kernel mode) puts CAUSE in E and stops: E = 729 * page + vector for a refused access. D is 1 when nothing trapped.
        .equ IVEC_AT, 2916

        .org  IVEC_AT - 9 * 5           ; vector -5: store to a read-only page
        JMP   h
        .org  IVEC_AT - 9 * 4           ; vector -4: no entry for the page
        JMP   h
        .org  IVEC_AT - 9 * 3           ; vector -3: forbidden instruction
        JMP   h
        .org  IVEC_AT + 9 * 3           ; vector 3: INT 3
        JMP   h

        .org  3100
_start: MOV   SP, 1000
        MOV   A, IVEC_AT
        MTS   IVEC, A
        MOV   D, 0
        MOV   A, 29160                  ; entry: page 40, right 0 (read only)
        MTS   CAUSE, A
        MOV   A, 364                    ; all five features and GUARD
        MTS   CFG, A
        MOV   A, 27
        MTS   FLAGS, A                  ; mode + from here on
        MOV   A, 5
try:    LD    B, [29889]                ; <- the attempt: page 41, not granted
        MOV   D, 1                      ; reached only when nothing trapped
        HLT                             ; forbidden in mode +: trap -3

h:      MFS   E, CAUSE
        HLT
