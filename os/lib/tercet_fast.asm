; tercet_fast.asm - what Tercet programs do most often: reading an item of a list (tercet.h).

        .text

        .func t_at                      ; int t_at(int list, int place, int line)
t_at:
        LD    B, [SP+2]
        LD    C, [SP+4]
        LD    D, [B]                    ; count
        TST   C
        JLT   .back
.look:  CMP   C, D
        JGE   .fail
        LD    A, [B+4]                  ; at
        ADD   C, C
        ADD   A, C
        LD    A, [A]
        RET
.back:  ADD   C, D                      ; from the end
        JGE   .look
.fail:  JMP   t_place                   ; the arguments match, and it says what is wrong
        .endfunc

        .func t_follow                  ; int t_follow(int pointer, int i, int line): struct t_pointer { base, place, count, step }
t_follow:
        LD    B, [SP+2]
        LD    C, [SP+4]
        LD    D, [B+2]                  ; place
        ADD   C, D
        TST   C
        JLT   .far
        LD    D, [B+6]                  ; step
        CMP   D, 1
        JEQ   .far
        JGT   .words
        TST   D
        JLT   .far                      ; -1: a field
        LD    B, [B]                    ; 0: a list
        LD    D, [B]                    ; count
        CMP   C, D
        JGE   .far
        LD    A, [B+4]                  ; at
        ADD   C, C
        ADD   A, C
        LD    A, [A]
        RET
.words: LD    D, [B+4]                  ; count
        CMP   C, D
        JGE   .far
        LD    A, [B]
        ADD   C, C
        ADD   A, C
        LD    A, [A]
        RET
.far:   JMP   __t_follow_far            ; the arguments match
        .endfunc

        .func t_turn                    ; int t_turn(int a, int n): a <<< n
t_turn:
        LD    A, [SP+2]
        LD    B, [SP+4]
        MOD   B, B, 18                  ; ROL looks at three trits of the count, -13 to 13
        CMP   B, 13
        JLE   .not_up
        SUB   B, B, 18
.not_up:
        CMP   B, -13
        JGE   .turn
        ADD   B, 18
.turn:  ROL   A, B
        RET
        .endfunc

        .func __t_dec_sum               ; int __t_dec_sum(int *r, const int *a, const int *b, int carry): twelve digits
__t_dec_sum:
        LD    D, [SP+2]
        LD    B, [SP+4]
        LD    E, [SP+6]
        LD    A, [SP+8]
        ADD   A, 193710244              ; a carry of 1 goes into the flag C
        LD    A, [B+2]
        LD    C, [E+2]
        ADC   A, C
        DAA   A
        ST    [D+2], A
        LD    A, [B]
        LD    C, [E]
        ADC   A, C
        DAA   A
        ST    [D], A
        MOV   A, 0
        ADC   A, 0
        RET
        .endfunc

        .func t_cycles                  ; int t_cycles(void)
t_cycles:
        MFS   A, CYC
        RET
        .endfunc
