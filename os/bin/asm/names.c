/* names.c - the table of all words. A word is looked up once per use; its entry says at once whether it is an
   instruction, a register, a directive or a symbol, so nothing is compared letter by letter twice. */
#include "asm.h"
#include "shapes.h"

/* A MOV is far more frequent than a HLT, but the order does not matter: the table finds them equally fast. */
struct instruction instructions[] = {
    { "NOP",  1,   I_NONE, 0, 0 },     { "HLT",  2,   I_NONE, 0, 0 },     { "RETI", 4,   I_NONE, 0, 0 },
    { "INT",  3,   I_TRAP, 0, 1 },     { "EI",   -1,  I_NONE, 1, 0 },     { "DI",   -1,  I_NONE, -1, 0 },
    { "MFS",  -2,  I_READ_SPECIAL, 0, 0 },                                { "MTS",  -3,  I_WRITE_SPECIAL, 0, 0 },
    { "MOV",  5,   I_MOVE, 0, 3 },
    { "ADD",  6,   I_ALU, 0, 3 },      { "SUB",  7,   I_ALU, 0, 3 },      { "ADC",  8,   I_ALU, 0, 3 },
    { "SBB",  9,   I_ALU, 0, 3 },      { "CMP",  10,  I_COMPARE, 0, 3 },
    { "NEG",  11,  I_UNARY, 0, 0 },    { "ABS",  12,  I_UNARY, 0, 0 },    { "SGN",  13,  I_UNARY, 0, 0 },
    { "AND",  14,  I_ALU, 0, 3 },      { "OR",   15,  I_ALU, 0, 3 },      { "XOR",  16,  I_ALU, 0, 3 },
    { "MSK",  17,  I_ALU, 0, 3 },      { "SHL",  18,  I_ALU, 0, 1 },      { "SHR",  19,  I_ALU, 0, 1 },
    { "ROL",  20,  I_ALU, 0, 1 },      { "NTI",  21,  I_UNARY, 0, 0 },    { "PTI",  22,  I_UNARY, 0, 0 },
    { "MUL",  23,  I_ALU, 0, 3 },      { "MULH", 24,  I_ALU, 0, 3 },      { "DIV",  25,  I_ALU, 0, 3 },
    { "MOD",  26,  I_ALU, 0, 3 },      { "CNS",  28,  I_ALU, 0, 3 },      { "DOT",  31,  I_ALU, 0, 3 },
    { "DAA",  29,  I_UNARY, 0, 0 },    { "DAS",  30,  I_UNARY, 0, 0 },
    { "MULW", 33,  I_PAIR, 0, 0 },     { "DIVM", 35,  I_PAIR, 0, 0 },
    { "BR3",  -8,  I_THREE_WAY, 0, 2 },                                   { "DJNZ", -9,  I_LOOP, 0, 3 },
    { "LD",   -14, I_LOAD, 0, 3 },     { "ST",   -15, I_STORE, 0, 3 },
    { "LDT",  -16, I_LOAD, 0, 3 },     { "STT",  -17, I_STORE, 0, 3 },
    { "LDA",  -18, I_LOAD_FIXED, 0, 2 },                                  { "STA",  -19, I_STORE_FIXED, 0, 2 },
    { "LDTA", -20, I_LOAD_FIXED, 0, 2 },                                  { "STTA", -21, I_STORE_FIXED, 0, 2 },
    { "SWP",  -22, I_SWAP, 0, 3 },
    { "LDP",  -23, I_LOAD_UP, 0, 0 },  { "STP",  -24, I_STORE_UP, 0, 0 },
    { "LDM",  -25, I_LOAD_DOWN, 0, 0 },                                   { "STM",  -26, I_STORE_DOWN, 0, 0 },
    { "LDTP", -27, I_LOAD_UP, 0, 0 },  { "STTP", -28, I_STORE_UP, 0, 0 },
    { "LDTM", -29, I_LOAD_DOWN, 0, 0 },                                   { "STTM", -30, I_STORE_DOWN, 0, 0 },
    { "IN",   -32, I_IN, 0, 1 },       { "OUT",  -33, I_OUT, 0, 1 },
    { "PUSH", -26, I_STACK, -4, 0 },   { "POP",  -23, I_STACK, -4, 0 },   { "TST",  14,  I_TEST, 0, 0 },
    { "JMP",  -5,  I_JUMP, 0, 3 },     { "CALL", -6,  I_JUMP, 0, 3 },     { "RET",  -7,  I_NONE, 0, 0 },
    { "SETGE", 27, I_SET, -4, 0 }, { "JGE", -5, I_JUMP, -4, 3 }, { "CALLGE", -6, I_JUMP, -4, 3 }, { "RETGE", -7, I_NONE, -4, 0 },
    { "SETNE", 27, I_SET, -3, 0 }, { "JNE", -5, I_JUMP, -3, 3 }, { "CALLNE", -6, I_JUMP, -3, 3 }, { "RETNE", -7, I_NONE, -3, 0 },
    { "SETLE", 27, I_SET, -2, 0 }, { "JLE", -5, I_JUMP, -2, 3 }, { "CALLLE", -6, I_JUMP, -2, 3 }, { "RETLE", -7, I_NONE, -2, 0 },
    { "SETCC", 27, I_SET, -1, 0 }, { "JCC", -5, I_JUMP, -1, 3 }, { "CALLCC", -6, I_JUMP, -1, 3 }, { "RETCC", -7, I_NONE, -1, 0 },
    { "SETAL", 27, I_SET, 0, 0 },  { "JAL", -5, I_JUMP, 0, 3 },  { "CALLAL", -6, I_JUMP, 0, 3 },  { "RETAL", -7, I_NONE, 0, 0 },
    { "SETCS", 27, I_SET, 1, 0 },  { "JCS", -5, I_JUMP, 1, 3 },  { "CALLCS", -6, I_JUMP, 1, 3 },  { "RETCS", -7, I_NONE, 1, 0 },
    { "SETLT", 27, I_SET, 2, 0 },  { "JLT", -5, I_JUMP, 2, 3 },  { "CALLLT", -6, I_JUMP, 2, 3 },  { "RETLT", -7, I_NONE, 2, 0 },
    { "SETEQ", 27, I_SET, 3, 0 },  { "JEQ", -5, I_JUMP, 3, 3 },  { "CALLEQ", -6, I_JUMP, 3, 3 },  { "RETEQ", -7, I_NONE, 3, 0 },
    { "SETGT", 27, I_SET, 4, 0 },  { "JGT", -5, I_JUMP, 4, 3 },  { "CALLGT", -6, I_JUMP, 4, 3 },  { "RETGT", -7, I_NONE, 4, 0 },
    { NULL, 0, 0, 0, 0 }
};

static struct name *table[2 * NAME_HALF + 1];
struct name **names = &table[NAME_HALF];

/* Two words with the same hash and length: compared two letters at a time, the last pair may overlap. */
int same_text(const char *a, const char *b, int length)
{
    const int *p = (const int *)a;
    const int *q = (const int *)b;
    int count = length / 2;
    while (count > 0) {
        if (*p != *q) {
            return 0;
        }
        p++;
        q++;
        count--;
    }
    return a[length - 1] == b[length - 1];
}

/* Finds a word or adds it. New ones are looked up once more in capitals, to see whether they are instructions,
   registers or directives; those are in the table in capitals from the start. */
struct name *find_name(const char *text, int length, int hash)
{
    struct name **place = &names[hash @ NAME_MASK];
    struct name *n = *place;
    while (n) {
        if (n->hash == hash && n->length == length && same_text(n->text, text, length)) {
            return n;
        }
        n = n->next;
    }
    n = keep(sizeof(struct name) + length);
    n->next = *place;
    *place = n;
    n->hash = hash;
    n->sym = NULL;
    n->scope = 0;
    n->meaning = 0;
    n->kind = W_PLAIN;
    n->form = FORM_R;
    n->length = length;
    memcpy(n->text, text, length);
    n->text[length] = 0;
    if (length <= 8) {
        char upper[9];
        struct name *known;
        strcpy(upper, n->text);
        strupr(upper);
        if (length > 3 && upper[length - 2] == '.' && (upper[length - 1] == 'I' || upper[length - 1] == 'L')) {
            /* JMP.L means the same as JMP, but in the form given. */
            upper[length - 2] = 0;
            known = name_of(upper);
            if (known->kind == W_INSTRUCTION) {
                n->kind = W_INSTRUCTION;
                n->meaning = known->meaning;
                n->form = upper[length - 1] == 'L' ? FORM_L : FORM_I;
            }
        } else if (strcmp(upper, n->text) != 0) {
            known = name_of(upper);
            n->kind = known->kind;
            n->meaning = known->meaning;
        }
    }
    return n;
}

struct name *name_of(const char *text)
{
    int hash = 0;
    const char *p;
    for (p = text; *p; p++) {
        hash += (hash << 3) + *p;
    }
    return find_name(text, p - text, hash);
}

static void meaning(const char *text, int kind, int value)
{
    struct name *n = name_of(text);
    n->kind = kind;
    n->meaning = value;
}

void names_start(void)
{
    static const char *registers[9] = { "SP", "FP", "Y", "X", "A", "B", "C", "D", "E" };
    for (int i = 0; instructions[i].text; i++) {
        meaning(instructions[i].text, W_INSTRUCTION, i);
    }
    for (int i = 0; i < 9; i++) {
        meaning(registers[i], W_REGISTER, i - 4);
    }
    for (int i = 0; directives[i]; i++) {
        char upper[12];
        meaning(strupr(strcpy(upper, directives[i])), W_DIRECTIVE, i);
    }
}
