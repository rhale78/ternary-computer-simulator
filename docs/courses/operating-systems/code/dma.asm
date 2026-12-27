; Draws a window, copies it and finds it again, with the block mover
; The chip U19 takes the bus and moves three trytes at a time. The program only
; writes orders to its ports and asks STATUS whether it is ready.
        .equ MOVER, -9                  ; write: 1 copies, 4 fills,
                                        ; -5 looks for a tryte that is not VALUE
        .equ STATUS, MOVER              ; read: + while it works, then 0
        .equ FROM, -8
        .equ TO, -7
        .equ COUNT, -6                  ; trytes in a row
        .equ ROWS, -5                   ; is 1 again after each order
        .equ VALUE, -10                 ; what a fill writes
        .equ FOUND, -13                 ; read: so many trytes before FROM it is
        .equ FROM_STEP, -11             ; from the end of a row ...
        .equ TO_STEP, -12               ; ... to the beginning of the next
        .equ MODE, 45                   ; video: 1 is graphics
        .equ SCREEN, 1594323            ; one tryte is one pixel, 243 in a row
        .equ BACK,  729 * -13 + 27 * -13 - 5    ; red, green, blue: -13 to 13
        .equ TITLE, 729 * 13 + 27 * 3 - 13
        .equ BODY,  729 * 9 + 27 * 9 + 7
        .equ FIRST,  SCREEN + 243 * 20 + 30     ; line 20, column 30
        .equ SECOND, SCREEN + 243 * 90 + 130

_start:
        MOV   A, 1
        OUT   MODE, A

        MOV   A, BACK                   ; the whole picture is one long row
        OUT   VALUE, A
        MOV   A, SCREEN
        OUT   TO, A
        MOV   A, 243 * 162
        OUT   COUNT, A
        MOV   A, 4
        OUT   MOVER, A
wait1:  IN    A, STATUS
        CMP   A, 0
        JGT   wait1

        MOV   A, BODY                   ; a rectangle: 50 rows of 80 pixels
        OUT   VALUE, A
        MOV   A, FIRST
        OUT   TO, A
        MOV   A, 80
        OUT   COUNT, A
        MOV   A, 50
        OUT   ROWS, A
        MOV   A, 243 - 80               ; so far it is to the next row
        OUT   TO_STEP, A
        MOV   A, 4
        OUT   MOVER, A
wait2:  IN    A, STATUS
        CMP   A, 0
        JGT   wait2

        MOV   A, TITLE                  ; its upper 8 rows in another colour
        OUT   VALUE, A                  ; COUNT and TO_STEP are still right
        MOV   A, FIRST
        OUT   TO, A
        MOV   A, 8
        OUT   ROWS, A
        MOV   A, 4
        OUT   MOVER, A
wait3:  IN    A, STATUS
        CMP   A, 0
        JGT   wait3

        MOV   A, FIRST                  ; and a copy of all of it
        OUT   FROM, A
        MOV   A, SECOND
        OUT   TO, A
        MOV   A, 50
        OUT   ROWS, A
        MOV   A, 243 - 80
        OUT   FROM_STEP, A
        MOV   A, 1
        OUT   MOVER, A
wait4:  IN    A, STATUS
        CMP   A, 0
        JGT   wait4

        MOV   A, BACK                   ; where is the first pixel that is not
        OUT   VALUE, A                  ; background?
        MOV   A, SCREEN
        OUT   FROM, A
        MOV   A, 243 * 162
        OUT   COUNT, A
        MOV   A, -5
        OUT   MOVER, A
wait5:  IN    A, STATUS
        CMP   A, 0
        JGT   wait5
        IN    A, FROM                   ; FROM stands behind the last move,
        IN    B, FOUND                  ; and FOUND counts back from there
        SUB   A, B                      ; now A is the same as FIRST
        HLT
