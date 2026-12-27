/* mini.c - a small compiler for the language Mini, written in Tern C.
   It reads a Mini program and writes TERN-1 assembly on the screen.

   Mini has integers, variables, arrays, + - * / %, comparisons, print, while and if.

     var n, total, t[10];
     n = 5;
     while (n > 0) { total = total + n; n = n - 1; }
     print total;

   Use:  mini [-t | -p | -c | -S | -R] [-O] [-B] file
     -t  print the tokens          -p  print the syntax tree        -c  only check
     -S  assembly, every value through the stack     -R  assembly, values in registers
     -O  fold constants, numbers inside instructions, SHL for * 3, 9, 27        -B  check array indexes

   The parts are in the order of the course: 1 scanner, 2 parser, 3 checks, 4 code through the stack,
   5 code in registers, 6 index checks. */

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>

#define MAXSRC  6000
#define MAXTOK  1500
#define MAXNODE 1500
#define MAXNAME 40
#define NAMELEN 12

/* ------------------------------------------------------------ part 1: the scanner */

enum {
    T_END, T_NUM, T_ID, T_VAR, T_PRINT, T_WHILE, T_IF, T_ELSE,
    T_PLUS, T_MINUS, T_STAR, T_SLASH, T_PERCENT, T_LP, T_RP, T_LB, T_RB, T_LC, T_RC,
    T_SEMI, T_COMMA, T_ASSIGN, T_LT, T_GT, T_LE, T_GE, T_EQ, T_NE
};

char *token_text[] = {
    "end", "number", "name", "var", "print", "while", "if", "else",
    "+", "-", "*", "/", "%", "(", ")", "[", "]", "{", "}",
    ";", ",", "=", "<", ">", "<=", ">=", "==", "!="
};

char *file_name;
char src[MAXSRC];
int tk[MAXTOK];                     /* kind of each token */
int tv[MAXTOK];                     /* its value: the number, or the number of the name */
int tl[MAXTOK];                     /* its line */
int ntok;
char names[MAXNAME][NAMELEN];
int nnames;

void fail(int line, char *message)
{
    fprintf(stderr, "%s line %d: %s\n", file_name, line, message);
    exit(1);
}

/* the number of a name, a new one if it is new */
int intern(char *name)
{
    int i;

    for (i = 0; i < nnames; i++) {
        if (strcmp(names[i], name) == 0) {
            return i;
        }
    }
    if (nnames >= MAXNAME || strlen(name) >= NAMELEN) {
        fail(0, "too many names, or a name that is too long");
    }
    strcpy(names[nnames], name);
    nnames++;
    return nnames - 1;
}

void add_token(int kind, int value, int line)
{
    if (ntok >= MAXTOK) {
        fail(line, "too many tokens");
    }
    tk[ntok] = kind;
    tv[ntok] = value;
    tl[ntok] = line;
    ntok++;
}

void scan(void)
{
    int i = 0;
    int line = 1;
    int c;
    int n;
    char word[NAMELEN];

    while (src[i] != 0) {
        c = src[i];
        if (c == '\n') {
            line++;
            i++;
        } else if (c == ' ' || c == '\t' || c == '\r') {
            i++;
        } else if (c == '#') {                      /* a comment goes to the end of the line */
            while (src[i] != 0 && src[i] != '\n') {
                i++;
            }
        } else if (isdigit(c)) {
            n = 0;
            while (isdigit(src[i])) {
                n = n * 10 + (src[i] - '0');
                i++;
            }
            add_token(T_NUM, n, line);
        } else if (isalpha(c) || c == '_') {
            n = 0;
            while (isalnum(src[i]) || src[i] == '_') {
                if (n < NAMELEN - 1) {
                    word[n] = src[i];
                    n++;
                }
                i++;
            }
            word[n] = 0;
            if (strcmp(word, "var") == 0) {
                add_token(T_VAR, 0, line);
            } else if (strcmp(word, "print") == 0) {
                add_token(T_PRINT, 0, line);
            } else if (strcmp(word, "while") == 0) {
                add_token(T_WHILE, 0, line);
            } else if (strcmp(word, "if") == 0) {
                add_token(T_IF, 0, line);
            } else if (strcmp(word, "else") == 0) {
                add_token(T_ELSE, 0, line);
            } else {
                add_token(T_ID, intern(word), line);
            }
        } else {
            i++;
            if (c == '+') {
                add_token(T_PLUS, 0, line);
            } else if (c == '-') {
                add_token(T_MINUS, 0, line);
            } else if (c == '*') {
                add_token(T_STAR, 0, line);
            } else if (c == '/') {
                add_token(T_SLASH, 0, line);
            } else if (c == '%') {
                add_token(T_PERCENT, 0, line);
            } else if (c == '(') {
                add_token(T_LP, 0, line);
            } else if (c == ')') {
                add_token(T_RP, 0, line);
            } else if (c == '[') {
                add_token(T_LB, 0, line);
            } else if (c == ']') {
                add_token(T_RB, 0, line);
            } else if (c == '{') {
                add_token(T_LC, 0, line);
            } else if (c == '}') {
                add_token(T_RC, 0, line);
            } else if (c == ';') {
                add_token(T_SEMI, 0, line);
            } else if (c == ',') {
                add_token(T_COMMA, 0, line);
            } else if (c == '=' && src[i] == '=') {
                i++;
                add_token(T_EQ, 0, line);
            } else if (c == '=') {
                add_token(T_ASSIGN, 0, line);
            } else if (c == '!' && src[i] == '=') {
                i++;
                add_token(T_NE, 0, line);
            } else if (c == '<' && src[i] == '=') {
                i++;
                add_token(T_LE, 0, line);
            } else if (c == '<') {
                add_token(T_LT, 0, line);
            } else if (c == '>' && src[i] == '=') {
                i++;
                add_token(T_GE, 0, line);
            } else if (c == '>') {
                add_token(T_GT, 0, line);
            } else {
                fail(line, "a character that Mini does not know");
            }
        }
    }
    add_token(T_END, 0, line);
}

void show_tokens(void)
{
    int i;

    for (i = 0; i < ntok; i++) {
        printf("%3d  line %-3d %-7s", i, tl[i], token_text[tk[i]]);
        if (tk[i] == T_NUM) {
            printf(" %d", tv[i]);
        } else if (tk[i] == T_ID) {
            printf(" %s", names[tv[i]]);
        }
        printf("\n");
    }
}

/* ------------------------------------------------------------ part 2: the parser */

enum { N_NUM, N_VAR, N_ELEM, N_BIN, N_NEG, N_DECL, N_ASSIGN, N_PRINT, N_WHILE, N_IF, N_BLOCK };

char *node_text[] = { "number", "variable", "element", "operator", "minus", "declare", "assign", "print", "while", "if", "block" };

int nk[MAXNODE];                    /* kind */
int nv[MAXNODE];                    /* a number, a name, or an operator */
int na[MAXNODE];                    /* first child, -1 if none */
int nb[MAXNODE];                    /* second child */
int nc[MAXNODE];                    /* third child */
int nn[MAXNODE];                    /* the next statement of the same list */
int nl[MAXNODE];                    /* the line */
int nnode;
int pos;                            /* the token that is looked at now */

int new_node(int kind, int value, int a, int b, int c)
{
    if (nnode >= MAXNODE) {
        fail(tl[pos], "the program is too big");
    }
    nk[nnode] = kind;
    nv[nnode] = value;
    na[nnode] = a;
    nb[nnode] = b;
    nc[nnode] = c;
    nn[nnode] = -1;
    nl[nnode] = tl[pos];
    nnode++;
    return nnode - 1;
}

void expect(int kind)
{
    char message[40];

    if (tk[pos] != kind) {
        sprintf(message, "I expected %s here", token_text[kind]);
        fail(tl[pos], message);
    }
    pos++;
}

int parse_expr(void);

int parse_primary(void)
{
    int n;
    int name;

    if (tk[pos] == T_NUM) {
        n = new_node(N_NUM, tv[pos], -1, -1, -1);
        pos++;
        return n;
    }
    if (tk[pos] == T_ID) {
        name = tv[pos];
        pos++;
        if (tk[pos] == T_LB) {
            pos++;
            n = new_node(N_ELEM, name, parse_expr(), -1, -1);
            expect(T_RB);
            return n;
        }
        return new_node(N_VAR, name, -1, -1, -1);
    }
    if (tk[pos] == T_LP) {
        pos++;
        n = parse_expr();
        expect(T_RP);
        return n;
    }
    fail(tl[pos], "I expected a number, a name or a bracket here");
    return 0;
}

int parse_unary(void)
{
    if (tk[pos] == T_MINUS) {
        pos++;
        return new_node(N_NEG, 0, parse_unary(), -1, -1);
    }
    return parse_primary();
}

int parse_term(void)
{
    int left = parse_unary();
    int op;

    while (tk[pos] == T_STAR || tk[pos] == T_SLASH || tk[pos] == T_PERCENT) {
        op = tk[pos];
        pos++;
        left = new_node(N_BIN, op, left, parse_unary(), -1);
    }
    return left;
}

int parse_sum(void)
{
    int left = parse_term();
    int op;

    while (tk[pos] == T_PLUS || tk[pos] == T_MINUS) {
        op = tk[pos];
        pos++;
        left = new_node(N_BIN, op, left, parse_term(), -1);
    }
    return left;
}

int parse_expr(void)
{
    int left = parse_sum();
    int op;

    if (tk[pos] >= T_LT && tk[pos] <= T_NE) {
        op = tk[pos];
        pos++;
        left = new_node(N_BIN, op, left, parse_sum(), -1);
    }
    return left;
}

int parse_statement(void);

/* { statements }  gives a block whose first child is the first statement */
int parse_block(void)
{
    int block;
    int last = -1;
    int s;

    expect(T_LC);
    block = new_node(N_BLOCK, 0, -1, -1, -1);
    while (tk[pos] != T_RC) {
        if (tk[pos] == T_END) {
            fail(tl[pos], "a } is missing at the end");
        }
        s = parse_statement();
        if (last < 0) {
            na[block] = s;
        } else {
            nn[last] = s;
        }
        last = s;
        while (nn[last] >= 0) {                     /* a declaration may bring several nodes */
            last = nn[last];
        }
    }
    pos++;
    return block;
}

int parse_declaration(void)
{
    int first = -1;
    int last = -1;
    int d;
    int name;
    int size;

    pos++;                                          /* var */
    for (;;) {
        if (tk[pos] != T_ID) {
            fail(tl[pos], "I expected a name here");
        }
        name = tv[pos];
        pos++;
        size = 0;
        if (tk[pos] == T_LB) {
            pos++;
            if (tk[pos] != T_NUM || tv[pos] < 1) {
                fail(tl[pos], "the size of an array is a number above 0");
            }
            size = tv[pos];
            pos++;
            expect(T_RB);
        }
        d = new_node(N_DECL, name, size, -1, -1);
        if (last < 0) {
            first = d;
        } else {
            nn[last] = d;
        }
        last = d;
        if (tk[pos] != T_COMMA) {
            break;
        }
        pos++;
    }
    expect(T_SEMI);
    return first;
}

int parse_statement(void)
{
    int n;
    int name;
    int index;
    int cond;
    int body;
    int other;

    if (tk[pos] == T_VAR) {
        return parse_declaration();
    }
    if (tk[pos] == T_PRINT) {
        pos++;
        n = new_node(N_PRINT, 0, parse_expr(), -1, -1);
        expect(T_SEMI);
        return n;
    }
    if (tk[pos] == T_WHILE) {
        pos++;
        expect(T_LP);
        cond = parse_expr();
        expect(T_RP);
        body = parse_block();
        return new_node(N_WHILE, 0, cond, body, -1);
    }
    if (tk[pos] == T_IF) {
        pos++;
        expect(T_LP);
        cond = parse_expr();
        expect(T_RP);
        body = parse_block();
        other = -1;
        if (tk[pos] == T_ELSE) {
            pos++;
            other = parse_block();
        }
        return new_node(N_IF, 0, cond, body, other);
    }
    if (tk[pos] == T_LC) {
        return parse_block();
    }
    if (tk[pos] == T_ID) {
        name = tv[pos];
        pos++;
        index = -1;
        if (tk[pos] == T_LB) {
            pos++;
            index = parse_expr();
            expect(T_RB);
        }
        expect(T_ASSIGN);
        n = new_node(N_ASSIGN, name, index, parse_expr(), -1);
        expect(T_SEMI);
        return n;
    }
    fail(tl[pos], "a statement begins with var, print, while, if, { or a name");
    return 0;
}

int program;                        /* the node of the whole program: a block */

void parse(void)
{
    int last = -1;
    int s;

    program = new_node(N_BLOCK, 0, -1, -1, -1);
    while (tk[pos] != T_END) {
        s = parse_statement();
        if (last < 0) {
            na[program] = s;
        } else {
            nn[last] = s;
        }
        last = s;
        while (nn[last] >= 0) {
            last = nn[last];
        }
    }
}

void show_tree(int n, int depth)
{
    int i;

    while (n >= 0) {
        for (i = 0; i < depth; i++) {
            printf("  ");
        }
        printf("%s", node_text[nk[n]]);
        if (nk[n] == N_NUM) {
            printf(" %d", nv[n]);
        } else if (nk[n] == N_VAR || nk[n] == N_ELEM || nk[n] == N_ASSIGN) {
            printf(" %s", names[nv[n]]);
        } else if (nk[n] == N_DECL) {
            printf(" %s", names[nv[n]]);
            if (na[n] > 0) {
                printf("[%d]", na[n]);
            }
        } else if (nk[n] == N_BIN) {
            printf(" %s", token_text[nv[n]]);
        }
        printf("\n");
        if (nk[n] != N_DECL) {
            if (na[n] >= 0) {
                show_tree(na[n], depth + 1);
            }
            if (nb[n] >= 0) {
                show_tree(nb[n], depth + 1);
            }
            if (nc[n] >= 0) {
                show_tree(nc[n], depth + 1);
            }
        }
        n = nn[n];
    }
}

/* ------------------------------------------------------------ part 3: names and kinds */

int size_of[MAXNAME];               /* -1 not declared, 0 a single number, above 0 an array of that size */

void check_expr(int n)
{
    if (nk[n] == N_VAR) {
        if (size_of[nv[n]] < 0) {
            fail(nl[n], "this name has not been declared");
        }
        if (size_of[nv[n]] > 0) {
            fail(nl[n], "this is an array: it needs an index in [ ]");
        }
    } else if (nk[n] == N_ELEM) {
        if (size_of[nv[n]] < 0) {
            fail(nl[n], "this name has not been declared");
        }
        if (size_of[nv[n]] == 0) {
            fail(nl[n], "this is a single number: it has no index");
        }
        check_expr(na[n]);
    } else if (nk[n] == N_BIN) {
        check_expr(na[n]);
        check_expr(nb[n]);
    } else if (nk[n] == N_NEG) {
        check_expr(na[n]);
    }
}

void check_list(int n)
{
    while (n >= 0) {
        if (nk[n] == N_DECL) {
            if (size_of[nv[n]] >= 0) {
                fail(nl[n], "this name is declared twice");
            }
            size_of[nv[n]] = na[n];
        } else if (nk[n] == N_ASSIGN) {
            if (size_of[nv[n]] < 0) {
                fail(nl[n], "this name has not been declared");
            }
            if (na[n] >= 0 && size_of[nv[n]] == 0) {
                fail(nl[n], "this is a single number: it has no index");
            }
            if (na[n] < 0 && size_of[nv[n]] > 0) {
                fail(nl[n], "this is an array: it needs an index in [ ]");
            }
            if (na[n] >= 0) {
                check_expr(na[n]);
            }
            check_expr(nb[n]);
        } else if (nk[n] == N_PRINT) {
            check_expr(na[n]);
        } else if (nk[n] == N_WHILE) {
            check_expr(na[n]);
            check_list(na[nb[n]]);
        } else if (nk[n] == N_IF) {
            check_expr(na[n]);
            check_list(na[nb[n]]);
            if (nc[n] >= 0) {
                check_list(na[nc[n]]);
            }
        } else if (nk[n] == N_BLOCK) {
            check_list(na[n]);
        }
        n = nn[n];
    }
}

void check(void)
{
    int i;

    for (i = 0; i < MAXNAME; i++) {
        size_of[i] = -1;
    }
    check_list(na[program]);
}

/* ------------------------------------------------------------ part 4 and 5: code */

int use_registers;                  /* -R: values in registers; else everything goes through the stack */
int optimise;                       /* -O */
int bounds;                         /* -B */
int labels;
char *reg_name[] = { "A", "B", "C", "D", "E" };

int new_label(void)
{
    labels++;
    return labels;
}

void put(char *text)
{
    printf("        %s\n", text);
}

/* -O: where both sides are numbers, work it out now */
void fold(int n)
{
    int a;
    int b;
    int v;

    if (n < 0) {
        return;
    }
    if (nk[n] == N_BIN) {
        fold(na[n]);
        fold(nb[n]);
        a = na[n];
        b = nb[n];
        if (nk[a] == N_NUM && nk[b] == N_NUM) {
            if (nv[n] == T_PLUS) {
                v = nv[a] + nv[b];
            } else if (nv[n] == T_MINUS) {
                v = nv[a] - nv[b];
            } else if (nv[n] == T_STAR) {
                v = nv[a] * nv[b];
            } else if (nv[n] == T_SLASH && nv[b] != 0) {
                v = nv[a] / nv[b];
            } else if (nv[n] == T_PERCENT && nv[b] != 0) {
                v = nv[a] % nv[b];
            } else {
                return;
            }
            nk[n] = N_NUM;
            nv[n] = v;
            na[n] = -1;
            nb[n] = -1;
        }
    } else if (nk[n] == N_NEG) {
        fold(na[n]);
        if (nk[na[n]] == N_NUM) {
            nv[n] = -nv[na[n]];
            nk[n] = N_NUM;
            na[n] = -1;
        }
    } else if (nk[n] == N_ELEM) {
        fold(na[n]);
    }
}

/* a power of 3 above 1: its exponent, else 0 */
int power_of_3(int v)
{
    int k = 0;

    if (v < 3) {
        return 0;
    }
    while (v % 3 == 0) {
        v = v / 3;
        k++;
    }
    return v == 1 ? k : 0;
}

void fold_list(int n)
{
    while (n >= 0) {
        if (nk[n] == N_ASSIGN) {
            fold(na[n]);
            fold(nb[n]);
        } else if (nk[n] == N_PRINT) {
            fold(na[n]);
        } else if (nk[n] == N_WHILE) {
            fold(na[n]);
            fold_list(na[nb[n]]);
        } else if (nk[n] == N_IF) {
            fold(na[n]);
            fold_list(na[nb[n]]);
            if (nc[n] >= 0) {
                fold_list(na[nc[n]]);
            }
        } else if (nk[n] == N_BLOCK) {
            fold_list(na[n]);
        }
        n = nn[n];
    }
}

/* the check of an index, in register r: the program stops with a message if it is outside */
void bounds_check(int n, char *r)
{
    int bad = new_label();
    int good = new_label();

    printf("        CMP   %s, 0\n", r);
    printf("        JLT   .L%d\n", bad);
    printf("        CMP   %s, %d\n", r, size_of[nv[n]]);
    printf("        JLT   .L%d\n", good);
    printf(".L%d:\n", bad);
    printf("        MOV   X, %d\n", size_of[nv[n]]);
    printf("        PUSH  X\n");
    printf("        PUSH  %s\n", r);
    printf("        MOV   X, %d\n", nl[n]);
    printf("        PUSH  X\n");
    printf("        CALL  mini_bounds\n");
    printf(".L%d:\n", good);
}

/* the address of an element, in X, from the index in register r (r is changed) */
void element_address(int n, char *r)
{
    if (bounds) {
        bounds_check(n, r);
    }
    printf("        ADD   %s, %s\n", r, r);                 /* a word is two trytes */
    printf("        MOV   X, v_%s\n", names[nv[n]]);
    printf("        ADD   X, %s\n", r);
}

char *op_name(int op)
{
    if (op == T_PLUS) {
        return "ADD";
    }
    if (op == T_MINUS) {
        return "SUB";
    }
    if (op == T_STAR) {
        return "MUL";
    }
    if (op == T_SLASH) {
        return "DIV";
    }
    return "MOD";
}

char *set_name(int op)
{
    if (op == T_LT) {
        return "SETLT";
    }
    if (op == T_GT) {
        return "SETGT";
    }
    if (op == T_LE) {
        return "SETLE";
    }
    if (op == T_GE) {
        return "SETGE";
    }
    if (op == T_EQ) {
        return "SETEQ";
    }
    return "SETNE";
}

/* the jump that is taken when the comparison is FALSE */
char *jump_if_false(int op)
{
    if (op == T_LT) {
        return "JGE";
    }
    if (op == T_GT) {
        return "JLE";
    }
    if (op == T_LE) {
        return "JGT";
    }
    if (op == T_GE) {
        return "JLT";
    }
    if (op == T_EQ) {
        return "JNE";
    }
    return "JEQ";
}

void gen(int n, int r);

/* leaves the value of n in register r (0 is A, 1 is B ...). Registers below r are in use. */
void gen(int n, int r)
{
    int k;
    int op;

    if (nk[n] == N_NUM) {
        printf("        MOV   %s, %d\n", reg_name[r], nv[n]);
    } else if (nk[n] == N_VAR) {
        printf("        LD    %s, [v_%s]\n", reg_name[r], names[nv[n]]);
    } else if (nk[n] == N_ELEM) {
        gen(na[n], r);
        element_address(n, reg_name[r]);
        printf("        LD    %s, [X]\n", reg_name[r]);
    } else if (nk[n] == N_NEG) {
        gen(na[n], r);
        printf("        NEG   %s\n", reg_name[r]);
    } else {                                                /* a binary operator */
        op = nv[n];
        if (optimise && op == T_STAR && nk[nb[n]] == N_NUM && power_of_3(nv[nb[n]]) > 0) {
            gen(na[n], r);                                  /* x * 3 is one SHL, and costs 3 cycles instead of 20 */
            printf("        SHL   %s, %d\n", reg_name[r], power_of_3(nv[nb[n]]));
            return;
        }
        if (optimise && nk[nb[n]] == N_NUM) {               /* the right side is a number: it goes into the instruction */
            gen(na[n], r);
            if (op >= T_LT) {
                printf("        CMP   %s, %d\n", reg_name[r], nv[nb[n]]);
                printf("        %-5s %s\n", set_name(op), reg_name[r]);
            } else {
                printf("        %-5s %s, %d\n", op_name(op), reg_name[r], nv[nb[n]]);
            }
            return;
        }
        if (use_registers && r < 4) {
            gen(na[n], r);
            gen(nb[n], r + 1);
            k = r + 1;
            if (op >= T_LT) {
                printf("        CMP   %s, %s\n", reg_name[r], reg_name[k]);
                printf("        %-5s %s\n", set_name(op), reg_name[r]);
            } else {
                printf("        %-5s %s, %s\n", op_name(op), reg_name[r], reg_name[k]);
            }
        } else {                                            /* through the stack: left, push, right, pop */
            gen(na[n], r);
            printf("        PUSH  %s\n", reg_name[r]);
            gen(nb[n], r);
            printf("        MOV   X, %s\n", reg_name[r]);
            printf("        POP   %s\n", reg_name[r]);
            if (op >= T_LT) {
                printf("        CMP   %s, X\n", reg_name[r]);
                printf("        %-5s %s\n", set_name(op), reg_name[r]);
            } else {
                printf("        %-5s %s, X\n", op_name(op), reg_name[r]);
            }
        }
    }
}

/* jumps to the label when the condition is false */
void gen_condition(int n, int label)
{
    if (nk[n] == N_BIN && nv[n] >= T_LT) {
        if (optimise && nk[nb[n]] == N_NUM) {
            gen(na[n], 0);
            printf("        CMP   A, %d\n", nv[nb[n]]);
        } else if (use_registers) {
            gen(na[n], 0);
            gen(nb[n], 1);
            printf("        CMP   A, B\n");
        } else {
            gen(na[n], 0);
            put("PUSH  A");
            gen(nb[n], 0);
            put("MOV   B, A");
            put("POP   A");
            put("CMP   A, B");
        }
        printf("        %-5s .L%d\n", jump_if_false(nv[n]), label);
    } else {
        gen(n, 0);
        put("CMP   A, 0");
        printf("        JEQ   .L%d\n", label);
    }
}

void gen_list(int n)
{
    int top;
    int end;

    while (n >= 0) {
        if (nk[n] == N_ASSIGN && na[n] < 0) {
            gen(nb[n], 0);
            printf("        ST    [v_%s], A\n", names[nv[n]]);
        } else if (nk[n] == N_ASSIGN) {
            gen(nb[n], 0);                                  /* the value in A, the index in B */
            put("PUSH  A");
            gen(na[n], 1);
            element_address(n, "B");
            put("POP   A");
            put("ST    [X], A");
        } else if (nk[n] == N_PRINT) {
            gen(na[n], 0);
            put("PUSH  A");
            put("CALL  mini_print");
            put("ADD   SP, 2");
        } else if (nk[n] == N_WHILE) {
            top = new_label();
            end = new_label();
            printf(".L%d:\n", top);
            gen_condition(na[n], end);
            gen_list(na[nb[n]]);
            printf("        JMP   .L%d\n", top);
            printf(".L%d:\n", end);
        } else if (nk[n] == N_IF) {
            top = new_label();
            end = new_label();
            gen_condition(na[n], top);
            gen_list(na[nb[n]]);
            if (nc[n] >= 0) {
                printf("        JMP   .L%d\n", end);
            }
            printf(".L%d:\n", top);
            if (nc[n] >= 0) {
                gen_list(na[nc[n]]);
                printf(".L%d:\n", end);
            }
        } else if (nk[n] == N_BLOCK) {
            gen_list(na[n]);
        }
        n = nn[n];
    }
}

void generate(void)
{
    int i;

    if (optimise) {
        fold_list(na[program]);
    }
    printf("; made by mini from %s\n", file_name);
    printf("        .text\n");
    printf("        .func mini_main\n");
    printf("mini_main:\n");
    gen_list(na[program]);
    put("MOV   A, 0");
    put("RET");
    printf("        .endfunc\n");
    printf("        .bss\n");
    for (i = 0; i < nnames; i++) {
        if (size_of[i] == 0) {
            printf("v_%s:   .space 2\n", names[i]);
        } else if (size_of[i] > 0) {
            printf("v_%s:   .space %d\n", names[i], 2 * size_of[i]);
        }
    }
}

/* ------------------------------------------------------------ the main program */

int main(int argc, char **argv)
{
    int i;
    int mode = 'R';
    FILE *in;
    int count;

    file_name = NULL;
    for (i = 1; i < argc; i++) {
        if (argv[i][0] == '-' && argv[i][1] != 0) {
            if (argv[i][1] == 'O') {
                optimise = 1;
            } else if (argv[i][1] == 'B') {
                bounds = 1;
            } else {
                mode = argv[i][1];
            }
        } else {
            file_name = argv[i];
        }
    }
    if (file_name == NULL) {
        fprintf(stderr, "use: mini [-t | -p | -c | -S | -R] [-O] [-B] file\n");
        return 1;
    }
    in = fopen(file_name, "rb");
    if (in == NULL) {
        fprintf(stderr, "cannot open %s\n", file_name);
        return 1;
    }
    count = fread(src, 1, MAXSRC - 1, in);
    src[count] = 0;
    fclose(in);

    scan();
    if (mode == 't') {
        show_tokens();
        return 0;
    }
    parse();
    if (mode == 'p') {
        show_tree(program, 0);
        return 0;
    }
    check();
    if (mode == 'c') {
        printf("%s: %d tokens, %d nodes, %d names: all right\n", file_name, ntok, nnode, nnames);
        return 0;
    }
    use_registers = mode == 'R';
    generate();
    return 0;
}
