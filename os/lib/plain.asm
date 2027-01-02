; plain.asm - the plain part of printf (printf.c): ordinary text and %d %x %t %z %s %c, each with - or 0 and a width, and for a
; text its most characters. That is nearly everything programs print, and in C it took two to three times as long.
;
; int __print_plain(FILE *f, const char **format, int **args)
;
; writes straight into the buffer of the file and stops in front of what it cannot do: another conversion, or one that
; does not fit into the buffer. Then *format and *args stand there and printf.c does this one. Returns how many it has written.
;
; X the format, Y the place in the buffer, FP the arguments, C how many characters may still come. One place stays free: a
; full buffer has to be written out, and __put in stdio.c does that.

        .text

        .func __print_plain
        .equ  PLAIN_END, 20             ; digits are written from here down: 18 trits at most
        .equ  PLAIN_WIDTH, 20
        .equ  PLAIN_START, 22           ; the conversion, behind its %
        .equ  PLAIN_FLAG, 24            ; -1 for -, 1 for 0
        .equ  PLAIN_FIRST, 26           ; where Y began
        .equ  PLAIN_BASE, 28
        .equ  PLAIN_F, 38
        .equ  PLAIN_FORMAT, 40
        .equ  PLAIN_ARGS, 42
__print_plain:
        PUSH  X
        PUSH  Y
        PUSH  FP
        SUB   SP, SP, 30
        LD    B, [SP+PLAIN_F]
        LD    X, [SP+PLAIN_FORMAT]
        LD    FP, [SP+PLAIN_ARGS]
        LD    X, [X]
        LD    FP, [FP]
        LD    Y, [B+2]                  ; buffer
        LD    C, [B+4]                  ; size
        LD    A, [B+6]                  ; pos
        LD    E, [B]                    ; handle: less than 0 for a string
        LDT   D, [B+10]                 ; writing
        ADD   Y, A
        ST    [SP+PLAIN_FIRST], Y
        SUB   C, A
        SUB   C, 1
        TST   E
        JLT   .next
        TST   D
        JEQ   .stop                     ; nothing was written to this file yet
.next:  CMP   C, 0
        JLE   .stop

.text:  LDT   A, [X]+
        CMP   A, '%'
        JEQ   .percent
        TST   A
        JEQ   .back
        STT   [Y]+, A
        DJNZ  C, .text
        JMP   .stop

; ---- a conversion: B flag, D width, E the most characters of a text or -1
.percent:
        ST    [SP+PLAIN_START], X
        LDT   A, [X]+
        MOV   B, 0
        MOV   D, 0
        MOV   E, -1
        CMP   A, 'd'
        JEQ   .decimal
        CMP   A, 's'
        JEQ   .string
        CMP   A, '-'
        JEQ   .left
        CMP   A, '0'
        JNE   .width
        MOV   B, 1
        LDT   A, [X]+
        JMP   .width
.left:  MOV   B, -1
.more:  LDT   A, [X]+
.width: CMP   A, '0'
        JLT   .point
        CMP   A, '9'
        JGT   .letter
        SUB   A, '0'
        ADD   A, D                      ; ten times the width is nine times and once
        SHL   D, D, 2
        ADD   D, A
        JMP   .more
.point: CMP   A, '.'
        JNE   .rest
        MOV   E, 0
.most:  LDT   A, [X]+
        CMP   A, '0'
        JLT   .rest
        CMP   A, '9'
        JGT   .letter
        SUB   A, '0'
        ADD   A, E
        SHL   E, E, 2
        ADD   E, A
        JMP   .most
.letter:
        CMP   A, 's'
        JEQ   .string
        TST   E
        JGE   .rest
        CMP   A, 'd'
        JEQ   .decimal
        CMP   A, 't'
        JEQ   .trits
        CMP   A, 'z'
        JEQ   .three
        CMP   A, 'c'
        JEQ   .char
        CMP   A, 'x'
        JNE   .rest
        MOV   A, 16
        JMP   .number

; ---- numbers: the digits come from the last one to the first
.decimal:
        MOV   A, 10
.number:
        ST    [SP+PLAIN_BASE], A
        ST    [SP+PLAIN_WIDTH], D
        ST    [SP+PLAIN_FLAG], B
        LD    A, [FP]+
        ADD   E, SP, PLAIN_END
        ABS   B, A
.digit: LD    D, [SP+PLAIN_BASE]
        CMP   B, D
        JLT   .last
        DIVM  D, B
        ADD   B, '0'
        CMP   B, '9'
        JGT   .high
.keep:  STT   -[E], B
        MOV   B, D
        JMP   .digit
.high:  ADD   B, 'a' - '9' - 1
        JMP   .keep
.last:  ADD   B, '0'
        CMP   B, '9'
        JLE   .first
        ADD   B, 'a' - '9' - 1
.first: STT   -[E], B
        TST   A
        JGE   .sized
        MOV   B, '-'
        STT   -[E], B
.sized: LD    D, [SP+PLAIN_WIDTH]
        ADD   A, SP, PLAIN_END
        SUB   A, E

; ---- A characters at E into a field of D
.field: CMP   D, A
        JGE   .wide
        MOV   D, A
.wide:  CMP   D, C
        JGT   .full
        SUB   C, D
        SUB   D, A                      ; how much there is to fill up
        JEQ   .copy
        LD    B, [SP+PLAIN_FLAG]
        TST   B
        JLT   .behind
        JGT   .zeros
        MOV   B, ' '
.fill:  STT   [Y]+, B
        DJNZ  D, .fill
.copy:  TST   A
        JEQ   .next
.char1: LDT   B, [E]+
        STT   [Y]+, B
        DJNZ  A, .char1
        JMP   .next
.zeros: LDT   B, [E]                    ; the sign stands in front of them
        CMP   B, '-'
        JNE   .zero
        STT   [Y]+, B
        ADD   E, 1
        SUB   A, 1
.zero:  MOV   B, '0'
        JMP   .fill
.behind:
        TST   A
        JEQ   .blank
.char2: LDT   B, [E]+
        STT   [Y]+, B
        DJNZ  A, .char2
.blank: MOV   B, ' '
.fill2: STT   [Y]+, B
        DJNZ  D, .fill2
        JMP   .next

; ---- balanced digits carry their sign themselves
.trits: ST    [SP+PLAIN_WIDTH], D
        ST    [SP+PLAIN_FLAG], B
        LD    A, [FP]+
        ADD   E, SP, PLAIN_END
.trit:  SHR   B, A, 1                   ; to the nearest, so what is left over is the lowest trit
        SHL   D, B, 1
        SUB   A, D
        JLT   .minus
        ADD   A, '0'
.one:   STT   -[E], A
        MOV   A, B
        TST   A
        JNE   .trit
        JMP   .sized
.minus: MOV   A, 'T'
        JMP   .one
.three: ST    [SP+PLAIN_WIDTH], D
        ST    [SP+PLAIN_FLAG], B
        LD    A, [FP]+
        ADD   E, SP, PLAIN_END
.group: SHR   B, A, 3
        SHL   D, B, 3
        SUB   A, D
        LDT   A, [A+__digits27+13]
        STT   -[E], A
        MOV   A, B
        TST   A
        JNE   .group
        JMP   .sized

; ---- %s and %c. With a 0 they are left to printf.c, and so is NULL
.string:
        TST   B
        JGT   .rest
        ST    [SP+PLAIN_FLAG], B
        LD    B, [FP]+
        TST   B
        JEQ   .full
        MOV   A, B
        TST   E
        JGE   .some
.all:   LDT   E, [A]+
        TST   E
        JNE   .all
        SUB   A, 1
        JMP   .long
.some:  JEQ   .long
        ST    [SP+PLAIN_WIDTH], D
.see:   LDT   D, [A]+
        TST   D
        JEQ   .ends
        DJNZ  E, .see
        JMP   .cut
.ends:  SUB   A, 1
.cut:   LD    D, [SP+PLAIN_WIDTH]
.long:  SUB   A, B
        MOV   E, B
        JMP   .field
.char:  TST   B
        JGT   .rest
        ST    [SP+PLAIN_FLAG], B
        LD    A, [FP]+
        ADD   E, SP, 0
        STT   [E], A
        MOV   A, 1
        JMP   .field

; ---- the end
.full:  SUB   FP, FP, 2                 ; the argument goes back
.rest:  LD    X, [SP+PLAIN_START]
.back:  SUB   X, X, 1
.stop:  LD    B, [SP+PLAIN_F]
        LD    A, [SP+PLAIN_FIRST]
        LD    C, [B+6]
        LD    D, [SP+PLAIN_FORMAT]
        LD    E, [SP+PLAIN_ARGS]
        SUB   A, Y
        SUB   C, A
        NEG   A, A
        ST    [B+6], C
        ST    [D], X
        ST    [E], FP
        ADD   SP, SP, 30
        POP   FP
        POP   Y
        POP   X
        RET
        .endfunc
