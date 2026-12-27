; STALLS.ASM - three loops to watch in the pipeline view.
;
; Start this program, open the pipeline view and slow the clock down to 10 Hz. The three loops take turns, a few
; rounds each, until you press a key. SPEED.C measures the same effects.

        .equ  EXIT, 1
        .equ  WRITE, 15
        .equ  SCREEN, 1
        .equ  READKEY, 35
        .equ  AT_ONCE, 0                ; readkey: answer 0 at once when there is no key
        .equ  TIMES, 81

        .text
_start:
        MOV   A, WRITE
        MOV   B, SCREEN
        MOV   C, text
        MOV   D, end - text
        INT   33

again:
; 1. A load followed by an instruction that needs the value. The value leaves memory one cycle too late to be
;    handed over, so the addition waits: a stall of one cycle in every round.
        MOV   A, 0
        MOV   C, TIMES
.wait:  LD    B, [number]
        ADD   A, B
        NOP
        DJNZ  C, .wait

; 2. The same work, but the instruction that does not depend on the load goes in between. No stall.
        MOV   A, 0
        MOV   C, TIMES
.good:  LD    B, [number]
        NOP
        ADD   A, B
        DJNZ  C, .good

; 3. A three-way branch that goes another way every time. The predictor of the T18 only knows "taken" and "not
;    taken", so it leaves BR3 alone. When the way leads elsewhere, the two instructions that were fetched behind
;    the branch are thrown away: two empty slots. Only the way for zero, which falls through, costs nothing.
        MOV   D, 0
        MOV   C, TIMES
.turn:  XOR   D, D, 1                   ; 0, 1, T, 0, 1, T ...: SUM turns a trit in a circle
        BR3   .minus, .plus
.zero:  ADD   A, 100
        JMP   .next
.minus: ADD   A, 10
        JMP   .next
.plus:  ADD   A, 1
.next:  DJNZ  C, .turn

        MOV   A, READKEY
        MOV   B, AT_ONCE
        INT   33
        CMP   A, 0
        JEQ   again                     ; no key yet: once more

        MOV   A, EXIT
        MOV   B, 0
        INT   33

        .data
number: .word 7
text:   .tryte "Three loops take turns until you press a key. Watch them in the pipeline view.\n"
end:
