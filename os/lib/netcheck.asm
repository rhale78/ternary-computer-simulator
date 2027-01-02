; netcheck.asm - the check of a block of a stream (net.c).
;
; For every tryte:  check = (check + tryte) * 797161 + 1.  797161 is 1111111111111 in base 3, thirteen ones, so the product is
; the sum of thirteen shifted copies. With a few shifts and additions that takes 12 cycles, a MUL 20.

        .text

        .func __net_check               ; int __net_check(int check, const char *data, int count)
__net_check:
        LD    A, [SP+2]
        LD    B, [SP+4]
        LD    C, [SP+6]
        CMP   C, 1
        JLT   .done
.loop:  LDT   D, [B]+
        ADD   A, D
        MOV   E, A                      ; 1 of the 13
        SHL   D, A, 1
        ADD   A, D                      ; 11
        SHL   D, A, 2
        ADD   A, D                      ; 1111
        SHL   D, A, 4
        ADD   A, D                      ; 11111111
        SHL   D, D, 4
        ADD   A, D                      ; twelve of them
        SHL   A, A, 1
        ADD   A, E
        ADD   A, 1
        DJNZ  C, .loop
.done:  RET
        .endfunc

; Since 2027-01-01 two computers that both know it use a sum of words instead, four times as fast. One sum counts the words, a
; second one adds up the first after every word, so the order of the words counts as well.

        .func __net_sum                 ; int __net_sum(int a, int b, const char *data, int count)
__net_sum:
        PUSH  X
        LD    A, [SP+4]
        LD    E, [SP+6]
        LD    B, [SP+8]
        LD    D, [SP+10]
        DIV   C, D, 8                   ; four words at a time
        JLE   .rest
.loop:  LD    D, [B]+
        LD    X, [B]+
        ADD   A, D
        ADD   E, A
        ADD   A, X
        LD    D, [B]+
        ADD   E, A
        LD    X, [B]+
        ADD   A, D
        ADD   E, A
        ADD   A, X
        ADD   E, A
        DJNZ  C, .loop
        LD    D, [SP+10]
.rest:  MOD   C, D, 8                   ; and the last ones one by one
        JLE   .done
.tail:  LDT   D, [B]+
        ADD   A, D
        ADD   E, A
        DJNZ  C, .tail
.done:  ROL   A, A, 5                   ; not 9: then two trytes that change places in the last word would go unnoticed
        ADD   A, E
        POP   X
        RET
        .endfunc

; Three small characters, -364 to 364, have six trits each and share a word. Six of them lie in three words when they are loose,
; and become two. That is done with shifts alone, because nobody has to make bits of them.

        .equ  LOW6, 364                 ; six trits of 1: with MSK it keeps the lowest six
        .equ  LOW9, 9841

        .func __net_pack                ; int __net_pack(char *to, const char *from, int groups)
__net_pack:                             ; 4 trytes for every 6; 0 when one of them was too large
        PUSH  X
        PUSH  Y
        PUSH  FP
        LD    Y, [SP+8]
        LD    B, [SP+10]
        LD    C, [SP+12]
        MOV   X, 0                      ; in the end: the largest trit that was in each place,
        MOV   FP, 0                     ; and the smallest one
.loop:  LD    A, [B]+                   ; a b
        LD    E, [B]+                   ; c d
        OR    X, A
        AND   FP, A
        MSK   D, A, LOW9
        SUB   A, D
        SHR   A, A, 3
        ADD   A, D
        OR    X, E
        AND   FP, E
        MSK   D, E, LOW9
        SUB   E, D
        SHL   D, D, 12
        ADD   A, D
        ST    [Y]+, A
        SHR   A, E, 9
        LD    E, [B]+                   ; e f
        OR    X, E
        AND   FP, E
        MSK   D, E, LOW9
        SUB   E, D
        SHL   D, D, 6
        ADD   A, D
        SHL   E, E, 3
        ADD   A, E
        ST    [Y]+, A
        DJNZ  C, .loop
        MOV   D, 186545268              ; the three upper trits of both trytes
        MSK   X, D
        MSK   FP, D
        MOV   A, 0
        TST   X
        JNE   .out
        TST   FP
        JNE   .out
        MOV   A, 1
.out:   POP   FP
        POP   Y
        POP   X
        RET
        .endfunc

        .func __net_unpack              ; void __net_unpack(char *to, const char *from, int groups)
__net_unpack:                           ; 6 trytes from every 4
        PUSH  X
        PUSH  Y
        LD    Y, [SP+6]
        LD    B, [SP+8]
        LD    C, [SP+10]
.loop:  LD    A, [B]+                   ; a b c
        LD    X, [B]+                   ; d e f
        MSK   D, A, LOW6
        SHR   E, A, 12
        SUB   A, D
        SHL   A, A, 6                   ; c falls out at the top, only b is left
        SHR   A, A, 3
        ADD   A, D
        ST    [Y]+, A
        MSK   D, X, LOW6
        SUB   X, D
        SHL   D, D, 9
        ADD   E, D
        ST    [Y]+, E
        SHR   D, X, 12
        SHL   D, D, 9
        SHL   X, X, 6
        SHR   X, X, 12
        ADD   X, D
        ST    [Y]+, X
        DJNZ  C, .loop
        POP   Y
        POP   X
        RET
        .endfunc
