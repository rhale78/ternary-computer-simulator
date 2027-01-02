/* syntax.c - which colour each character gets. A line at a time, with one number carried from line to line:
   0, or STATE_COMMENT inside a C comment. */
#include "edit.h"

/* Kinds of characters, so that most decisions are one look into a table. */
enum { K_OTHER, K_SPACE, K_LETTER, K_DIGIT, K_QUOTE, K_SPECIAL };

static char kinds[128];

/* All words, in one table for all languages. The low five trits of a sum of the characters are the
   place to start looking: cutting trits off is one instruction, a division would be twenty. */
#define SLOTS 729
struct word { const char *text; char length; char language; char colour; };
static struct word words[SLOTS];

static const char c_keywords[] =
    "auto break case const continue default do else enum extern for goto if register return sizeof static "
    "struct switch typedef union volatile while branch neg zero pos asm inline";
static const char c_types[] =
    "char int trit void long short signed unsigned FILE va_list NULL EOF";
static const char asm_words[] =
    "MOV ADD SUB ADC SBB CMP NEG ABS SGN AND OR XOR MSK SHL SHR ROL NTI PTI CNS DOT MUL MULH MULW DIV MOD DIVM SET "
    "JMP CALL RET BR3 DJNZ LD ST LDT STT LDA STA LDTA STTA LDP STP LDM STM LDTP STTP LDTM STTM SWP IN OUT "
    "NOP HLT INT RETI SEI MFS MTS EI DI PUSH POP TST "
    "JLT JEQ JGT JGE JNE JLE JCS JCC RETLT RETEQ RETGT RETGE RETNE RETLE CALLLT CALLEQ CALLGT CALLGE CALLNE "
    "CALLLE SETLT SETEQ SETGT SETGE SETNE SETLE SETCS SETCC";
static const char asm_registers[] =
    "A B C D E X Y FP SP PC FLAGS EPC EFL IVEC CFG CYC CAUSE SCR0 SCR1";
static const char asm_directives[] =
    ".TEXT .DATA .BSS .ORG .EQU .TRYTE .WORD .ASCIZ .SPACE .ALIGN .GLOBAL .INCLUDE .MACRO .ENDM .FUNC .ENDFUNC .LINE";
static const char bat_words[] =
    "ECHO SET IF NOT EXIST ERRORLEVEL FOR IN DO GOTO CALL PAUSE SHIFT EXIT CD CHDIR CLS COPY DATE DEL ERASE DIR HELP "
    "MD MKDIR PATH PROMPT RD RMDIR REN RENAME TIME TYPE VER VOL ON OFF";
/* The same words as in the tables of BASIC: keys[] in token.c, and those of function.c and math.c. A test compares them. */
static const char bas_words[] =
    "AND APPEND AS BEEP BRANCH CALL CASE CHAIN CHDIR CIRCLE CLEAR CLOSE CLS COLOR COMMON CONST CONT DATA DECLARE DEFDBL DEFINT DEFLNG DEFSNG "
    "DEFSTR DELETE DIM DO DRAW EDIT ELSE ELSEIF END ENDIF ENVIRON ERROR EXIT FILES FLIP FOR FUNCTION GET GOSUB GOTO IF INPUT IS KILL LET "
    "LINE LIST LOAD LOCATE LOOP LSET MKDIR MOD NAME NEGATIVE NEW NEXT NOT ON OPEN OPTION OR OUT OUTPUT PAINT PALETTE PLAY POKE POSITIVE PRINT PSET PUT "
    "RANDOMIZE READ REDIM REM RENUM RESET RESTORE RESUME RETURN RMDIR RSET RUN SAVE SCREEN SELECT SHARED SHELL SLEEP SOUND STATIC STEP STOP "
    "SUB SWAP SYSTEM THEN TO TROFF TRON TYPE UNTIL USING VIEW WEND WHILE WIDTH WINDOW WRITE XOR ZERO";
static const char bas_functions[] =
    "ABS ASC ATN BASE27$ CBRT CDBL CHR$ CINT CLNG COMMAND$ COS CSNG CSRLIN DATE$ ENVIRON$ EOF ERL ERR EXP FIX FRE FREEFILE HELD HEX$ INKEY$ INP INPUT$ INSTR INT LBOUND LCASE$ LEFT$ LEN LIKE LOC LOF LOG "
    "LOG2 LOG3 LTRIM$ MID$ MOUSE OCT$ PART$ PARTS PEEK PI PLAY POINT POS REPLACE$ RGB RIGHT$ RND RTRIM$ SEEK SGN SHELL SIN SPACE$ SQR STICK STR$ STRIG STRING$ TAN TIME$ TIMER TRIM$ TRIT "
    "TRIT$ UBOUND UCASE$ VAL VARPTR$";

/* The words of the language, as in words[] of token.c of TERCET; then those that begin a line or a block of their own. */
static const char tct_words[] =
    "LET VAR LIVE FUN CLASS ROLE NEW PROP HIDDEN SELF SUPER IF ELIF MAYBE ELSE MATCH WHILE FOR IN IS WITH BREAK CONTINUE RETURN "
    "TRY CATCH ALWAYS FAIL ASSERT SAY WRITE ASK AND OR NOT YES NO NOTHING USE FN THEN END DO WHERE "
    "ON WHEN ONCE EVERY AFTER ERASE TOGETHER DEFER RETRY STOP WAIT UNTIL PASS CHOICE PACKED TABLE WINDOW SHOW TRUSTED BY SORT "
    "INTERRUPTIBLE TEST YIELD GRAPHICS";
static const char tct_types[] = "INT TRYTE TRIT REAL DECIMAL TEXT TRUTH LIST MAP BIG SET";

static int slot_for(int sum)
{
    return (sum @ 0t111111) + 364;
}

static void add_words(const char *list, int language, int colour)
{
    while (*list) {
        const char *start = list;
        int sum = language;
        int slot;
        while (*list > ' ') {
            sum = 3 * sum + *list++;
        }
        slot = slot_for(sum);
        while (words[slot].text) {
            slot = slot + 1 < SLOTS ? slot + 1 : 0;
        }
        words[slot].text = start;
        words[slot].length = list - start;
        words[slot].language = language;
        words[slot].colour = colour;
        while (*list == ' ') {
            list++;
        }
    }
}

static int find_word(const char *s, int length, int sum, int language, int colour)
{
    int slot = slot_for(sum);
    int fold = language != LANG_C;
    while (words[slot].text) {
        struct word *w = &words[slot];
        if (w->length == length && w->language == language) {
            const char *a = s;
            const char *b = w->text;
            int left = length;
            while (left > 0) {
                int c = *a++;
                if (fold && c >= 'a' && c <= 'z') {
                    c -= 32;
                }
                if (c != *b++) {
                    break;
                }
                left--;
            }
            if (left == 0) {
                return w->colour;
            }
        }
        slot = slot + 1 < SLOTS ? slot + 1 : 0;
    }
    return colour;
}

void syntax_start(void)
{
    for (int c = 0; c < 128; c++) {
        kinds[c] = isalpha(c) || c == '_' ? K_LETTER : isdigit(c) ? K_DIGIT : c <= ' ' ? K_SPACE : K_OTHER;
    }
    kinds['"'] = K_QUOTE;
    kinds['\''] = K_QUOTE;
    kinds['/'] = K_SPECIAL;
    kinds['#'] = K_SPECIAL;
    kinds[';'] = K_SPECIAL;
    kinds['.'] = K_SPECIAL;
    kinds['%'] = K_SPECIAL;
    kinds[':'] = K_SPECIAL;
    kinds['@'] = K_SPECIAL;
    add_words(c_keywords, LANG_C, C_KEYWORD);
    add_words(c_types, LANG_C, C_TYPE);
    add_words(asm_words, LANG_ASM, C_KEYWORD);
    add_words(asm_registers, LANG_ASM, C_TYPE);
    add_words(asm_directives, LANG_ASM, C_DIRECTIVE);
    add_words(bat_words, LANG_BAT, C_KEYWORD);
    add_words(bas_words, LANG_BAS, C_KEYWORD);
    add_words(bas_functions, LANG_BAS, C_TYPE);
    add_words(tct_words, LANG_TCT, C_KEYWORD);
    add_words(tct_types, LANG_TCT, C_TYPE);
}

int syntax_language(const char *path)
{
    char *extension = path_extension(path);
    if (stricmp(extension, ".C") == 0 || stricmp(extension, ".H") == 0) {
        return LANG_C;
    }
    if (stricmp(extension, ".ASM") == 0) {
        return LANG_ASM;
    }
    if (stricmp(extension, ".BAS") == 0) {
        return LANG_BAS;
    }
    if (stricmp(extension, ".TCT") == 0) {
        return LANG_TCT;
    }
    return stricmp(extension, ".BAT") == 0 ? LANG_BAT : LANG_NONE;
}

static int kind_of(int c)
{
    return c >= 0 && c < 128 ? kinds[c] : c > 0 && isalpha(c) ? K_LETTER : K_OTHER;
}

int syntax_word(int c)
{
    int kind = kind_of(c);
    return kind == K_LETTER || kind == K_DIGIT;
}

/* --- pieces that all languages have --- each returns the place behind what it coloured */

static int paint_to(char *colours, int from, int to, int colour)
{
    while (from < to) {
        colours[from++] = colour;
    }
    return to;
}

static int string_end(const char *s, int from, int count, int escapes)
{
    int quote = s[from++];
    while (from < count) {
        int c = s[from++];
        if (c == quote) {
            break;
        }
        if (escapes && c == '\\') {
            from++;
        }
    }
    return from < count ? from : count;
}

static int name_end(const char *s, int from, int count)
{
    while (from < count) {
        int c = s[from];
        int kind = c >= 0 && c < 128 ? kinds[c] : kind_of(c);
        if (kind != K_LETTER && kind != K_DIGIT) {
            break;
        }
        from++;
    }
    return from;
}

/* Reads a word from `start` and returns the place behind it; its colour goes to *colour. */
static int word_end(const char *s, int start, int count, int language, int *colour)
{
    int i = start;
    int sum = language;
    int fold = language != LANG_C;
    do {
        int c = s[i++];
        if (fold && c >= 'a' && c <= 'z') {
            c -= 32;
        }
        sum = 3 * sum + c;
    } while (i < count && s[i] >= 0 && s[i] < 128 && (kinds[s[i]] == K_LETTER || kinds[s[i]] == K_DIGIT));
    if (language == LANG_BAS && i < count && (s[i] == '$' || s[i] == '%')) {
        sum = 3 * sum + s[i++];                            /* LEFT$ is a function, but LINE$ is a variable */
    }
    *colour = find_word(s + start, i - start, sum, language, *colour);
    return i;
}

/* --- C --- */

/* The place behind the end of a comment, or -1 when it goes on. */
static int comment_end(const char *s, int from, int count)
{
    while (from + 1 < count) {
        if (s[from] == '*' && s[from + 1] == '/') {
            return from + 2;
        }
        from++;
    }
    return -1;
}

static int c_line(int state, const char *s, int count, char *colours)
{
    int i = 0;
    int fresh = 1;                     /* nothing but blanks so far */
    if (state) {
        i = comment_end(s, 0, count);
        if (i < 0) {
            paint_to(colours, 0, count, C_COMMENT);
            return STATE_COMMENT;
        }
        paint_to(colours, 0, i, C_COMMENT);
    }
    while (i < count) {
        int c = s[i];
        int kind = c >= 0 && c < 128 ? kinds[c] : kind_of(c);
        int start = i;
        if (kind == K_SPACE) {
            colours[i++] = C_TEXT;
            continue;
        }
        if (kind == K_LETTER) {
            int colour = C_TEXT;
            i = word_end(s, i, count, LANG_C, &colour);
            paint_to(colours, start, i, colour);
        } else if (kind == K_DIGIT) {
            i = paint_to(colours, i, name_end(s, i, count), C_NUMBER);
        } else if (kind == K_QUOTE) {
            i = paint_to(colours, i, string_end(s, i, count, 1), C_STRING);
        } else if (c == '/' && i + 1 < count && s[i + 1] == '/') {
            i = paint_to(colours, i, count, C_COMMENT);
        } else if (c == '/' && i + 1 < count && s[i + 1] == '*') {
            i = comment_end(s, i + 2, count);
            if (i < 0) {
                paint_to(colours, start, count, C_COMMENT);
                return STATE_COMMENT;
            }
            paint_to(colours, start, i, C_COMMENT);
        } else if (c == '#' && fresh) {
            i++;
            while (i < count && s[i] == ' ') {
                i++;
            }
            i = name_end(s, i, count);
            if (i - start >= 8 && strncmp(s + i - 7, "include", 7) == 0) {
                paint_to(colours, start, i, C_DIRECTIVE);
                start = i;
                while (i < count && s[i] != '>' && s[i] != '/') {
                    i++;
                }
                i += i < count && s[i] == '>';
                paint_to(colours, start, i, C_STRING);
            } else {
                paint_to(colours, start, i, C_DIRECTIVE);
            }
        } else {
            colours[i++] = C_TEXT;
        }
        fresh = 0;
    }
    return 0;
}

/* --- assembly --- */

static int asm_line(const char *s, int count, char *colours)
{
    int i = 0;
    while (i < count) {
        int c = s[i];
        int kind = kind_of(c);
        int start = i;
        if (c == ';') {
            i = paint_to(colours, i, count, C_COMMENT);
        } else if (kind == K_LETTER || c == '.') {
            int colour = C_TEXT;
            i = word_end(s, i, count, LANG_ASM, &colour);
            if (i < count && s[i] == ':') {
                i++;
                colour = C_DIRECTIVE;                      /* a label */
            }
            paint_to(colours, start, i, colour);
        } else if (c == '@') {                             /* @x is the symbol x, not the register */
            i = paint_to(colours, i, name_end(s, i + 1, count), C_TEXT);
        } else if (kind == K_DIGIT) {
            i = paint_to(colours, i, name_end(s, i, count), C_NUMBER);
        } else if (kind == K_QUOTE) {
            i = paint_to(colours, i, string_end(s, i, count, 1), C_STRING);
        } else {
            colours[i++] = C_TEXT;
        }
    }
    return 0;
}

/* --- batch files --- */

static int bat_line(const char *s, int count, char *colours)
{
    int i = 0;
    while (i < count && (s[i] == ' ' || s[i] == '@')) {
        colours[i++] = C_TEXT;
    }
    if (i < count && s[i] == ':') {
        paint_to(colours, i, count, C_DIRECTIVE);
        return 0;
    }
    if (count - i >= 3 && strnicmp(s + i, "REM", 3) == 0 && (count - i == 3 || s[i + 3] == ' ')) {
        paint_to(colours, i, count, C_COMMENT);
        return 0;
    }
    while (i < count) {
        int c = s[i];
        int kind = kind_of(c);
        int start = i;
        if (kind == K_LETTER) {
            int colour = C_TEXT;
            i = word_end(s, i, count, LANG_BAT, &colour);
            paint_to(colours, start, i, colour);
        } else if (c == '%') {                             /* %1, %NAME% or %%F */
            i++;
            if (i < count && s[i] == '%') {
                i++;
            }
            i = name_end(s, i, count);
            i += i < count && s[i] == '%';
            paint_to(colours, start, i, C_NUMBER);
        } else if (c == '"') {
            i = paint_to(colours, i, string_end(s, i, count, 0), C_STRING);
        } else {
            colours[i++] = c == '>' || c == '<' || c == '|' ? C_TYPE : C_TEXT;
        }
    }
    return 0;
}

/* --- BASIC --- */

/* The place behind a number: 42, 1.5E-3, 0x1F, &H1F, 0t+0- or 5%; the same place when & begins no number. It ends where BASIC sees the end, so 1 TO 9 may also
   be written 1TO 9. */
static int basic_number_end(const char *s, int i, int count)
{
    int kind = i + 2 < count && (s[i] == '0' || s[i] == '&') ? toupper(s[i + 1]) : 0;
    int digit = kind ? s[i + 2] : 0;
    int point = 0;
    if (s[i] == '&' && (kind == 'H' && isxdigit(digit) || kind == 'B' && (digit == '0' || digit == '1') || kind == 'O' && digit >= '0' && digit <= '7')) {
        i = name_end(s, i + 1, count);
        return i + (i < count && s[i] == '&');
    }
    if (kind == 'X' && isxdigit(digit) || kind == 'Z' && isalnum(digit)) {
        return name_end(s, i, count);
    }
    if (kind == 'T' && digit && strchr("01Tt+-", digit)) {
        const char *digits = digit == '+' || digit == '-' ? "0+-" : "01Tt";
        for (i += 2; i < count && s[i] && strchr(digits, s[i]); i++) {
        }
        return i;
    }
    if (s[i] == '&') {
        return i;
    }
    while (i < count && (isdigit(s[i]) || s[i] == '.' && !point)) {
        point |= s[i++] == '.';
    }
    if (i + 1 < count && toupper(s[i]) == 'E') {
        int first = i + 1 + (s[i + 1] == '+' || s[i + 1] == '-');
        if (first < count && isdigit(s[first])) {
            for (i = first; i < count && isdigit(s[i]); i++) {
            }
        }
    }
    return i + (i < count && (s[i] == '%' || s[i] == '&' || s[i] == '#' || s[i] == '!'));
}

static int bas_line(const char *s, int count, char *colours)
{
    int i = 0;
    int fresh = 1;                     /* nothing but blanks and a line number so far */
    int data = 0;                      /* behind DATA words are only texts */
    while (i < count) {
        int c = s[i];
        int kind = kind_of(c);
        int start = i;
        if (c == '\'') {
            i = paint_to(colours, i, count, C_COMMENT);
        } else if (kind == K_LETTER) {
            int colour = C_TEXT;
            i = word_end(s, i, count, LANG_BAS, &colour);
            if (data || start && s[start - 1] == '.') {    /* p.name is a field */
                colour = C_TEXT;
            } else if (i - start == 3 && strnicmp(s + start, "REM", 3) == 0) {
                i = count;
                colour = C_COMMENT;
            } else if (fresh && colour == C_TEXT && i < count && s[i] == ':') {
                i++;
                colour = C_DIRECTIVE;                      /* a label */
            }
            data |= i - start == 4 && strnicmp(s + start, "DATA", 4) == 0;
            paint_to(colours, start, i, colour);
        } else if (kind == K_DIGIT || c == '.' && i + 1 < count && isdigit(s[i + 1]) || c == '&' && basic_number_end(s, i, count) > i) {
            i = paint_to(colours, i, basic_number_end(s, i, count), C_NUMBER);
        } else if (c == '"') {
            i = paint_to(colours, i, string_end(s, i, count, 0), C_STRING);
        } else {
            data &= c != ':';
            colours[i++] = c == '?' ? C_KEYWORD : C_TEXT;  /* ? is short for PRINT */
        }
        fresh &= kind == K_SPACE || kind == K_DIGIT;
    }
    return 0;
}

/* --- Tercet --- */

static int tct_line(const char *s, int count, char *colours)
{
    int i = 0;
    while (i < count) {
        int c = s[i];
        int kind = kind_of(c);
        int start = i;
        if (c == '#') {
            i = paint_to(colours, i, count, C_COMMENT);
        } else if (kind == K_LETTER) {
            int colour = C_TEXT;
            i = word_end(s, i, count, LANG_TCT, &colour);
            if (start && s[start - 1] == '.') {            /* names.sort is a method */
                colour = C_TEXT;
            }
            paint_to(colours, start, i, colour);
        } else if (kind == K_DIGIT) {
            i = basic_number_end(s, i, count);
            while (i < count && (isdigit(s[i]) || s[i] == '_' || s[i] == 'd')) {
                i++;                                       /* 1_000, 2.50d */
            }
            paint_to(colours, start, i, C_NUMBER);
        } else if (c == '"') {
            i = paint_to(colours, i, string_end(s, i, count, 1), C_STRING);
        } else {
            colours[i++] = C_TEXT;
        }
    }
    return 0;
}

int syntax_line(int language, int state, const char *s, int count, char *colours)
{
    switch (language) {
    case LANG_C:
        return c_line(state, s, count, colours);
    case LANG_ASM:
        return asm_line(s, count, colours);
    case LANG_BAT:
        return bat_line(s, count, colours);
    case LANG_BAS:
        return bas_line(s, count, colours);
    case LANG_TCT:
        return tct_line(s, count, colours);
    }
    memset(colours, C_TEXT, count);
    return 0;
}

/* --- where do comments begin and end? --- */

/* Runs through any piece of C text, which may begin and end in the middle of a line or a string, and returns
   the state behind it. States: 0 code, 1 after a slash, 2 comment to the end of the line, 3 comment, 4 comment
   after a star, 5 string, 6 string after a backslash, 7 and 8 the same between single quotes. */
int syntax_scan(int state, const char *s, int count)
{
    const char *end = s + count;
    while (s < end) {
        int c = *s++;
        if (state == 0) {
            if (c > '/') {                                 /* letters, digits: by far the most */
                continue;
            }
            state = c == '/' ? 1 : c == '"' ? 5 : c == '\'' ? 7 : 0;
        } else if (state == 3) {
            if (c == '*') {
                state = 4;
            }
        } else if (state == 2) {
            if (c == '\n') {
                state = 0;
            }
        } else if (state == 1) {
            state = c == '/' ? 2 : c == '*' ? 3 : c == '"' ? 5 : c == '\'' ? 7 : 0;
        } else if (state == 4) {
            state = c == '/' ? 0 : c == '*' ? 4 : 3;
        } else if (state == 5 || state == 7) {
            if (c == '\\') {
                state++;
            } else if (c == '\n' || c == (state == 5 ? '"' : '\'')) {
                state = 0;
            }
        } else {
            state--;                                       /* the character after a backslash */
        }
    }
    return state;
}
