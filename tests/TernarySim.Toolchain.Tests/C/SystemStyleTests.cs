namespace TernarySim.Toolchain.Tests.C;

/// <summary>Small programs in the style of the kernel, the shell and the editor: each runs plain and optimised.</summary>
public class SystemStyleTests
{
    private const string Text = """
        int strlen(char *s) { char *p = s; while (*p) { p++; } return p - s; }
        int strcmp(char *a, char *b) { while (*a && *a == *b) { a++; b++; } return *a <=> *b; }
        char *strcpy(char *d, char *s) { char *r = d; while ((*d++ = *s++)) { } return r; }
        char *strcat(char *d, char *s) { strcpy(d + strlen(d), s); return d; }
        char *strchr(char *s, int c) { for (; *s; s++) { if (*s == c) { return s; } } return c ? 0 : s; }
        void *memcpy(void *d, void *s, int n) { char *a = d, *b = s; while (n--) { *a++ = *b++; } return d; }
        void *memset(void *d, int c, int n) { char *a = d; while (n-- > 0) { *a++ = c; } return d; }
        int isdigit(int c) { return c >= '0' && c <= '9'; }
        int isspace(int c) { return c == ' ' || (c >= 9 && c <= 13); }
        int toupper(int c) { return c >= 'a' && c <= 'z' ? c - 'a' + 'A' : c; }

        """;

    /// <summary>Everything in body goes through putc, puts and show; the output must match exactly.</summary>
    private static void Expect(string expected, string globals, string body)
    {
        CProgram.Expect(expected, Text + globals + "\nint main() {\n" + body + "\nreturn 0; }\n");
    }

    [Fact]
    public void Printf_with_width_padding_and_bases()
    {
        Expect("[   42|42   |-0042|00ff|abc  |  abc|x|%|1T0|-193710244|0]", """
            char out[100]; int used;
            void emit(int c) { if (used < sizeof(out) - 1) { out[used++] = c; } }
            int digits(char *to, int n, int base) { int i = 0; do { int d = n % base; to[i++] = d < 10 ? '0' + d : 'a' + d - 10; n /= base; } while (n); return i; }
            int printf(char *f, ...) {
                va_list a; char t[20]; int c;
                va_start(a, f); used = 0;
                while ((c = *f++)) {
                    int left = 0, zero = 0, width = 0, n = 0, neg = 0; char *s;
                    if (c != '%') { emit(c); continue; }
                    for (;; f++) { if (*f == '-') left = 1; else if (*f == '0') zero = 1; else break; }
                    while (isdigit(*f)) { width = width * 10 + *f++ - '0'; }
                    switch (c = *f++) {
                        case 'd': { int v = va_arg(a, int); if (v < 0) { neg = 1; v = -v; } n = digits(t, v, 10); break; }
                        case 'x': n = digits(t, va_arg(a, int), 16); break;
                        case 't': { int v = va_arg(a, int); do { t[n++] = "T01"[__trit(v, 0) + 1]; v >>= 1; } while (v); break; }
                        case 's': s = va_arg(a, char *); n = strlen(s); if (!left) while (width-- > n) emit(' '); { char *p = s; while (*p) emit(*p++); } if (left) while (width-- > n) emit(' '); continue;
                        case 'c': emit(va_arg(a, int)); continue;
                        default: emit(c); continue;
                    }
                    int pad = width - n - neg;
                    if (neg && zero) emit('-');
                    if (!left) while (pad-- > 0) emit(zero ? '0' : ' ');
                    if (neg && !zero) emit('-');
                    while (n) emit(t[--n]);
                    if (left) while (pad-- > 0) emit(' ');
                }
                va_end(a); out[used] = 0; return used;
            }
            """, """printf("[%5d|%-5d|%05d|%04x|%-5s|%5s|%c|%%|%t|%d|%d]", 42, 42, -42, 255, "abc", "abc", 'x', 6, -193710244, 0); puts(out);""");
    }

    [Fact]
    public void Linked_list_insert_sort_remove_reverse()
    {
        Expect("1 2 3 5 8 9 | 1 3 5 8 | 8 5 3 1 | 4 ", """
            struct node { int value; struct node *next; }; struct node pool[20]; int taken; struct node *spare;
            struct node *make(int v) { struct node *n; if (spare) { n = spare; spare = n->next; } else { n = &pool[taken++]; } n->value = v; n->next = 0; return n; }
            void insert(struct node **head, int v) { struct node **p = head; struct node *n = make(v); while (*p && (*p)->value < v) { p = &(*p)->next; } n->next = *p; *p = n; }
            int drop(struct node **head, int v) { for (; *head; head = &(*head)->next) { if ((*head)->value == v) { struct node *n = *head; *head = n->next; n->next = spare; spare = n; return 1; } } return 0; }
            struct node *reverse(struct node *h) { struct node *r = 0; while (h) { struct node *t = h->next; h->next = r; r = h; h = t; } return r; }
            void print(struct node *n) { for (; n; n = n->next) show(n->value); puts("| "); }
            """, """
            struct node *list = 0; int i; int in[] = { 5, 2, 9, 1, 8, 3 };
            for (i = 0; i < sizeof(in) / sizeof(in[0]); i++) insert(&list, in[i]);
            print(list); drop(&list, 2); drop(&list, 9); drop(&list, 77); print(list); list = reverse(list); print(list);
            insert(&list, 7); insert(&list, 7); show(taken - 2);
            """);
    }

    [Fact]
    public void Line_editor_with_backspace_insert_and_history()
    {
        Expect("<hello><heXllo><heXlo><first><> 2 ", """
            struct line { char text[16]; int length; int at; }; struct line now; char history[4][16]; int count;
            void insert(struct line *l, int c) { int i; if (l->length >= sizeof(l->text) - 1) return; for (i = l->length; i > l->at; i--) l->text[i] = l->text[i - 1]; l->text[l->at++] = c; l->text[++l->length] = 0; }
            void back(struct line *l) { if (l->at == 0) return; int i; for (i = --l->at; i < l->length; i++) l->text[i] = l->text[i + 1]; l->length--; }
            void key(int k) {
                switch (k) {
                    case 8: back(&now); break;
                    case 13: strcpy(history[count++ % 4], now.text); now.length = now.at = 0; now.text[0] = 0; break;
                    case -1: if (now.at > 0) now.at--; break;
                    case -2: if (now.at < now.length) now.at++; break;
                    case -3: strcpy(now.text, history[(count - 1) % 4]); now.at = now.length = strlen(now.text); break;
                    default: if (k >= 32) insert(&now, k);
                }
            }
            void type(char *s) { while (*s) key(*s++); }
            void print() { putc('<'); puts(now.text); putc('>'); }
            """, """
            type("first\r"); type("hello"); print(); key(-1); key(-1); key(-1); key('X'); print(); key(-2); key(-2); key(8); print();
            type("\r"); key(-3); { struct line keep = now; count--; key(-3); print(); now = keep; } count++; while (now.length) { now.at = now.length; key(8); } print(); putc(' '); show(count);
            """);
    }

    [Fact]
    public void Command_line_splits_into_words()
    {
        Expect("3:copy,a b.txt,c:\\x;0:;1:dir;", """
            int split(char *s, char **argv, int most) {
                int n = 0;
                while (n < most - 1) {
                    while (isspace(*s)) s++;
                    if (!*s) break;
                    if (*s == '"') { argv[n++] = ++s; while (*s && *s != '"') s++; }
                    else { argv[n++] = s; while (*s && !isspace(*s)) s++; }
                    if (*s) *s++ = 0;
                }
                argv[n] = 0; return n;
            }
            void run(char *text) { char line[40]; char *argv[8]; int i, n; strcpy(line, text); n = split(line, argv, 8); putc('0' + n); putc(':'); for (i = 0; argv[i]; i++) { if (i) putc(','); puts(argv[i]); } putc(';'); }
            """, """run("  copy \"a b.txt\"\tc:\\x "); run("   "); run("dir");""");
    }

    [Fact]
    public void Path_normalisation()
    {
        Expect("\\A\\C \\ \\X\\Y.TXT \\B ", """
            char *normal(char *out, char *in) {
                char *w = out; *w = 0;
                while (*in) {
                    char part[14]; int n = 0;
                    while (*in == '\\' || *in == '/') in++;
                    while (*in && *in != '\\' && *in != '/') { if (n < 13) part[n++] = toupper(*in); in++; }
                    part[n] = 0;
                    if (n == 0 || !strcmp(part, ".")) continue;
                    if (!strcmp(part, "..")) { while (w > out && *--w != '\\') { } *w = 0; continue; }
                    *w++ = '\\'; strcpy(w, part); w += n;
                }
                if (w == out) strcpy(out, "\\");
                return out;
            }
            """, """
            char b[64]; char *t[] = { "\\a\\b\\..\\c", "\\a\\..\\..", "x//./y.txt", "\\a\\..\\b\\", 0 }; char **p;
            for (p = t; *p; p++) { puts(normal(b, *p)); putc(' '); }
            """);
    }

    [Fact]
    public void Wildcard_match_recursive()
    {
        Expect("1 1 0 1 0 1 1 ", """
            int match(char *p, char *s) {
                for (; *p; p++, s++) {
                    if (*p == '*') { while (*++p == '*') { } if (!*p) return 1; for (; *s; s++) { if (match(p, s)) return 1; } return 0; }
                    if (!*s || (*p != '?' && toupper(*p) != toupper(*s))) return 0;
                }
                return !*s;
            }
            """, """show(match("*.txt", "readme.TXT")); show(match("a?c", "abc")); show(match("a?c", "ac")); show(match("*", "")); show(match("*.c", "a.cc")); show(match("a*b*c", "aXXbYYbZc")); show(match("", ""));""");
    }

    [Fact]
    public void Expression_calculator_by_recursive_descent()
    {
        Expect("7 9 -4 2 E 100 ", """
            char *at; int failed;
            int sum();
            int peek() { while (*at == ' ') at++; return *at; }
            int atom() {
                int n = 0;
                if (peek() == '(') { at++; n = sum(); if (peek() != ')') failed = 1; else at++; return n; }
                if (*at == '-') { at++; return -atom(); }
                if (!isdigit(*at)) { failed = 1; return 0; }
                while (isdigit(*at)) n = n * 10 + (*at++ - '0');
                return n;
            }
            int product() { int n = atom(); for (;;) { switch (peek()) { case '*': at++; n *= atom(); break; case '/': { int d; at++; d = atom(); if (d) n /= d; else failed = 1; break; } default: return n; } } }
            int sum() { int n = product(); while (peek() == '+' || *at == '-') { if (*at++ == '+') n += product(); else n -= product(); } return n; }
            void run(char *s) { at = s; failed = 0; int n = sum(); if (failed || peek()) puts("E "); else show(n); }
            """, """run("1 + 2 * 3"); run("(1+2)*3"); run("-(8 / 2)"); run("20/3/3"); run("5/0"); run("((((100))))");""");
    }

    [Fact]
    public void Heap_with_first_fit_and_joining()
    {
        Expect("1 1 1 1 0 1 200 ", """
            struct block { int size; int used; struct block *next; }; char heap[200]; struct block *first;
            void init() { first = (struct block *)heap; first->size = sizeof(heap) - sizeof(struct block); first->used = 0; first->next = 0; }
            void *alloc(int n) {
                struct block *b;
                n = (n + 1) / 2 * 2;
                for (b = first; b; b = b->next) {
                    if (b->used || b->size < n) continue;
                    if (b->size > n + sizeof(struct block)) {
                        struct block *rest = (struct block *)((char *)(b + 1) + n);
                        rest->size = b->size - n - sizeof(struct block); rest->used = 0; rest->next = b->next; b->size = n; b->next = rest;
                    }
                    b->used = 1; return b + 1;
                }
                return 0;
            }
            void release(void *p) { struct block *b = (struct block *)p - 1; b->used = 0; for (b = first; b && b->next;) { if (!b->used && !b->next->used) { b->size += sizeof(struct block) + b->next->size; b->next = b->next->next; } else b = b->next; } }
            """, """
            init(); char *a = alloc(50), *b = alloc(51), *c = alloc(20); show(b - a == 56); show(c - b == 58); memset(b, 7, 51); release(b); show(alloc(40) == b); release(b); release(a);
            show(alloc(100) == a); show(alloc(100) != 0); release(a); release(c); show(first->next == 0); show(first->size + sizeof(struct block));
            """);
    }

    [Fact]
    public void Ring_buffer_between_interrupt_and_reader()
    {
        Expect("0 7 1 2 3 4 5 6 7 -1 8 ", """
            volatile int head, tail; char ring[8]; int lost;
            void arrive(int c) { int next = (head + 1) % 8; if (next == tail) { lost++; return; } ring[head] = c; head = next; }
            int take() { int c; if (head == tail) return -1; c = ring[tail]; tail = (tail + 1) % 8; return c; }
            """, """int i, c; for (i = 1; i <= 7; i++) arrive(i); show(lost); show(head - tail); for (; (c = take()) >= 0;) show(c); show(take()); arrive(8); arrive(9); show(take());""");
    }

    [Fact]
    public void Scheduler_picks_the_next_ready_process()
    {
        Expect("1 2 0 2 0 -1 ", """
            enum state { FREE, READY, SLEEPING, DEAD }; typedef struct process { char name[8]; enum state state; int wake; int ticks; struct process *parent; } process;
            process table[4] = { { "idle", READY }, { "sh", READY }, { "edit", READY }, { "", FREE } }; process *current = table;
            process *next() { process *p = current; int i; for (i = 0; i < 4; i++) { if (++p == table + 4) p = table; if (p->state == READY) { p->ticks++; return current = p; } } return 0; }
            """, """
            show(next() - table); show(next() - table); show(next() - table); table[1].state = SLEEPING; show(next() - table); show(next()->ticks > 1 ? 0 : 1);
            table[0].state = table[2].state = DEAD; { process *p = next(); show(p ? p - table : -1); }
            """);
    }

    [Fact]
    public void Directory_entries_in_a_sector()
    {
        Expect("A.TXT 100 B.EXE 200000 2 0 ", """
            #define ENTRY 27
            #define NAME 13
            char sector[729]; struct entry { char name[NAME]; char attr; int start; int size; char pad[ENTRY - NAME - 1 - 4]; };
            int add(char *name, int size) { struct entry *e = (struct entry *)sector; int i; for (i = 0; i < 729 / ENTRY; i++, e++) { if (e->name[0] == 0) { strcpy(e->name, name); e->start = i * 3 + 1; e->size = size; return i; } } return -1; }
            struct entry *find(char *name) { char *p; for (p = sector; p < sector + sizeof sector; p += ENTRY) { if (!strcmp(p, name)) return (struct entry *)p; } return 0; }
            """, """
            int i; add("A.TXT", 100); add("B.EXE", 200000);
            for (i = 0; sector[i * ENTRY]; i++) { struct entry *e = (struct entry *)&sector[i * ENTRY]; puts(e->name); putc(' '); show(e->size); }
            show(sizeof(struct entry) == ENTRY ? i : -1); show(find("C") != 0);
            """);
    }

    [Fact]
    public void Text_buffer_with_a_gap()
    {
        Expect("hello world|hello, world|hello, wold|10 1|", """
            char buffer[32]; int gap, after = 32;
            void move(int to) { while (gap > to) buffer[--after] = buffer[--gap]; while (gap < to) buffer[gap++] = buffer[after++]; }
            void insert(char *s) { while (*s && gap < after) buffer[gap++] = *s++; }
            void print() { int i; for (i = 0; i < 32; i++) { if (i == gap) i = after; if (i < 32) putc(buffer[i]); } putc('|'); }
            int lines() { int n = 1; int i; for (i = 0; i < gap; i++) n += buffer[i] == '\n'; return n; }
            """, """insert("hello world"); move(3); print(); move(5); insert(","); print(); move(9); after++; print(); move(gap + 2); show(gap - 1); putc('0' + lines()); putc('|');""");
    }

    [Fact]
    public void Number_parsing_and_state_machine()
    {
        Expect("42 -17 255 -9 0 | ident number string op | ", """
            int parse(char *s) { int sign = 1, n = 0, base = 10; while (isspace(*s)) s++; if (*s == '-') { sign = -1; s++; } else if (*s == '+') s++;
                if (*s == '0' && (s[1] == 'x' || s[1] == 'X')) { base = 16; s += 2; } else if (s[0] == '0' && s[1] == 't') { base = 3; s += 2; }
                for (;; s++) { int d; int c = toupper(*s); if (isdigit(c)) d = c - '0'; else if (c >= 'A' && c <= 'F' && base == 16) d = c - 'A' + 10; else if (c == 'T' && base == 3) d = -1; else break; if (d >= base) break; n = n * base + d; } return n * sign; }
            enum { START, IDENT, NUMBER, STRING }; char *names[] = { "op", "ident", "number", "string" };
            void scan(char *s) { int state = START; for (;; s++) { int c = *s; switch (state) {
                case START: if (!c) return; if (isspace(c)) break; if (isdigit(c)) state = NUMBER; else if (toupper(c) >= 'A' && toupper(c) <= 'Z') state = IDENT; else if (c == '"') state = STRING; else { puts(names[START]); putc(' '); } break;
                case STRING: if (c == '"') { puts(names[state]); putc(' '); state = START; } break;
                case NUMBER: if (isdigit(c)) break; goto done;
                case IDENT: if (isdigit(c) || toupper(c) >= 'A' && toupper(c) <= 'Z') break;
                done: puts(names[state]); putc(' '); state = START; s--; break; } } }
            """, """show(parse("  42x")); show(parse("-17")); show(parse("0xfF")); show(parse("0tT00")); show(parse("")); puts("| "); scan("a1 22\"x y\"+"); puts("| ");""");
    }

    [Fact]
    public void Sorting_with_a_compare_function()
    {
        Expect("-5 0 1 3 7 7 12 | ant bee cat dog | 12 7 7 3 1 0 -5 ", """
            void sort(void *base, int n, int size, int (*compare)(void *, void *)) {
                char *a = base; int gap, i, j, k;
                for (gap = n / 2; gap > 0; gap /= 2) for (i = gap; i < n; i++) for (j = i - gap; j >= 0; j -= gap) {
                    char *x = a + j * size, *y = x + gap * size; if (compare(x, y) <= 0) break;
                    for (k = 0; k < size; k++) { char t = x[k]; x[k] = y[k]; y[k] = t; }
                }
            }
            int up(void *a, void *b) { return *(int *)a <=> *(int *)b; } int down(void *a, void *b) { return -up(a, b); }
            int text(void *a, void *b) { return strcmp(*(char **)a, *(char **)b); }
            """, """
            int n[] = { 7, -5, 12, 3, 0, 7, 1 }, i; char *s[4] = { "dog", "ant", "cat", "bee" };
            sort(n, 7, sizeof(int), up); for (i = 0; i < 7; i++) show(n[i]); puts("| "); sort(s, 4, sizeof s[0], text); for (i = 0; i < 4; i++) { puts(s[i]); putc(' '); } puts("| "); sort(n, 7, 2, &down); for (i = 0; i < 7; i++) show(n[i]);
            """);
    }

    [Fact]
    public void Quick_sort_and_binary_search()
    {
        Expect("0 1 2 3 4 5 6 7 8 9 | 4 -1 ", """
            void quick(int *a, int lo, int hi) { int i = lo, j = hi, m = a[(lo + hi) / 2]; while (i <= j) { while (a[i] < m) i++; while (a[j] > m) j--; if (i <= j) { int t = a[i]; a[i++] = a[j]; a[j--] = t; } } if (lo < j) quick(a, lo, j); if (i < hi) quick(a, i, hi); }
            int search(int *a, int n, int v) { int lo = 0, hi = n - 1; while (lo <= hi) { int m = (lo + hi) / 2; branch (a[m] <=> v) { neg: lo = m + 1; zero: return m; pos: hi = m - 1; } } return -1; }
            """, """int a[10], i; for (i = 0; i < 10; i++) a[i] = i * 7 % 10; quick(a, 0, 9); for (i = 0; i < 10; i++) show(a[i]); puts("| "); show(search(a, 10, 4)); show(search(a, 10, 11));""");
    }

    [Fact]
    public void Hash_table_with_chains()
    {
        Expect("3 1 0 2 40 ", """
            struct entry { char key[8]; int value; struct entry *next; }; struct entry store[50], *table[13]; int used;
            int hash(char *s) { int h = 0; while (*s) h = h * 5 + *s++; h %= 13; return h < 0 ? h + 13 : h; }
            struct entry *get(char *k, int make) { struct entry **p = &table[hash(k)]; while (*p) { if (strcmp((*p)->key, k) == 0) return *p; p = &(*p)->next; } if (!make) return 0; *p = &store[used++]; strcpy((*p)->key, k); return *p; }
            """, """
            get("one", 1)->value = 1; get("three", 1)->value = 3; get("one", 1)->value++; show(get("three", 0)->value); show(get("two", 0) == 0); show(get("x", 0) != 0); show(used);
            { int i; char k[4] = "k00"; for (i = 0; i < 40; i++) { k[1] = '0' + i / 10; k[2] = '0' + i % 10; get(k, 1)->value = i; } int good = 0; for (i = 0; i < 40; i++) { k[1] = '0' + i / 10; k[2] = '0' + i % 10; good += get(k, 0)->value == i; } show(good); }
            """);
    }

    [Fact]
    public void Function_table_of_shell_commands()
    {
        Expect("echo:b c;add=5;?nope;exit ", """
            typedef int (*handler)(int argc, char **argv); int done;
            static int echo(int argc, char **argv) { int i; puts("echo:"); for (i = 1; i < argc; i++) { if (i > 1) putc(' '); puts(argv[i]); } putc(';'); return 0; }
            static int add(int argc, char **argv) { int n = 0; while (--argc) n += **++argv - '0'; puts("add="); putc('0' + n); putc(';'); return n; }
            static int leave(int argc, char **argv) { done = 1; puts("exit "); return 0; }
            static struct { char *name; handler run; } commands[] = { { "echo", echo }, { "add", add }, { "exit", leave }, { 0 } };
            int run(char **argv) { int argc = 0, i; while (argv[argc]) argc++; for (i = 0; commands[i].name; i++) if (!strcmp(commands[i].name, argv[0])) return (*commands[i].run)(argc, argv); putc('?'); puts(argv[0]); putc(';'); return -1; }
            """, """char *a[] = { "echo", "b", "c", 0 }, *b[] = { "add", "2", "3", 0 }, *c[] = { "nope", 0 }, *d[] = { "exit", 0 }; char **all[] = { a, b, c, d }; int i; for (i = 0; !done; i++) run(all[i]);""");
    }

    [Fact]
    public void Screen_cells_and_scrolling()
    {
        Expect("ab..|cd..|.... 5 ", """
            #define COLS 4
            #define ROWS 3
            struct cell { char c; char attr; }; struct cell screen[ROWS][COLS]; int row, col; char attr = 5;
            void clear(int r) { int i; for (i = 0; i < COLS; i++) { screen[r][i].c = '.'; screen[r][i].attr = attr; } }
            void scroll() { int r, i; for (r = 1; r < ROWS; r++) for (i = 0; i < COLS; i++) screen[r - 1][i] = screen[r][i]; clear(ROWS - 1); }
            void newline() { col = 0; if (++row == ROWS) { scroll(); row--; } }
            void put(int c) { if (c == '\n') { newline(); return; } screen[row][col].c = c; if (++col == COLS) newline(); }
            """, """int i, j; char *s = "x\nab\ncd\n"; for (i = 0; i < ROWS; i++) clear(i); while (*s) put(*s++); for (i = 0; i < ROWS; i++) { if (i) putc('|'); for (j = 0; j < COLS; j++) putc(screen[i][j].c); } putc(' '); show(screen[2][3].attr);""");
    }

    [Fact]
    public void Matrix_and_running_totals()
    {
        Expect("19 22 43 50 | 1 3 6 10 15 | 4 1 3 ", """
            void multiply(int a[2][2], int b[2][2], int c[2][2]) { int i, j, k; for (i = 0; i < 2; i++) for (j = 0; j < 2; j++) { c[i][j] = 0; for (k = 0; k < 2; k++) c[i][j] += a[i][k] * b[k][j]; } }
            """, """
            int a[2][2] = { { 1, 2 }, { 3, 4 } }, b[2][2] = { 5, 6, 7, 8 }, c[2][2], i, j; multiply(a, b, c); for (i = 0; i < 2; i++) for (j = 0; j < 2; j++) show(c[i][j]); puts("| ");
            int t[5] = { 1, 2, 3, 4, 5 }; for (i = 1; i < 5; i++) t[i] += t[i - 1]; for (i = 0; i < 5; i++) show(t[i]); puts("| ");
            int most = 0, count[4] = { 0 }; char *s = "abacadab"; while (*s) { int n = ++count[*s++ - 'a']; if (n > most) most = n; } show(most); show(count[3]); show(count[0] - count[2]);
            """);
    }

    [Fact]
    public void Numbers_wrap_in_a_random_generator()
    {
        long seed = 12345;
        System.Text.StringBuilder expected = new();
        for (int i = 0; i < 20; i++)
        {
            seed = Core.T3.Wrap18((seed * 1664525) + 101390422);
            expected.Append(Math.Abs(seed / 729 % 100)).Append(' ');
        }
        Expect(expected.ToString(), "int seed = 12345; int rand() { seed = seed * 1664525 + 101390422; int n = seed / 729 % 100; return n < 0 ? -n : n; }", "int i; for (i = 0; i < 20; i++) show(rand());");
    }

    [Fact]
    public void Undo_with_a_union_and_a_stack()
    {
        Expect("5 9 'q' 9 5 0 ", """
            struct action { int kind; union { int number; char letter; struct { char a, b; } pair; } u; }; struct action stack[8]; int top; int number; char letter;
            void set(int n) { struct action a; a.kind = 1; a.u.number = number; stack[top++] = a; number = n; }
            void setc(char c) { struct action *a = &stack[top++]; a->kind = 2; a->u.letter = letter; letter = c; }
            int undo() { if (!top) return 0; struct action a = stack[--top]; if (a.kind == 1) number = a.u.number; else letter = a.u.letter; return a.kind; }
            """, """set(5); show(number); set(9); show(number); setc('q'); putc(39); putc(letter); putc(39); putc(' '); undo(); show(number); undo(); show(number); undo(); show(undo() + letter);""");
    }

    [Fact]
    public void Trits_as_flags_and_logic()
    {
        Expect("1 0 -1 | 0 1 | -4 13 | +0- ", """
            #define BOLD 1
            #define UNDER 3
            #define BLINK 9
            int flag(int set, int bit) { return __trit(set / bit * 1, 0); }
            void ternary(int n, int width) { while (width--) putc("-0+"[__trit(n, width) + 1]); }
            """, """
            int set = BOLD - BLINK; show(set @ BOLD ? 1 : 0); show(__trit(set, 1)); show(__trit(set, 2)); puts("| ");
            show((set & 0) == -9 ? 0 : 5); show((set | 0) == 1); puts("| ");
            int inverted = ~4; show(inverted); show(13 @ 0t111); puts("| "); ternary(8, 3); putc(' ');
            """);
    }

    [Fact]
    public void Copy_loops_of_every_shape()
    {
        Expect("abcdef abcdef abcdef fedcba bcdef ababab ", "", """
            char s[8] = "abcdef", d[8]; int i, n; char *p, *q;
            for (i = 0; s[i]; i++) d[i] = s[i]; d[i] = 0; puts(d); putc(' ');
            memset(d, 0, 8); i = -1; do { i++; d[i] = s[i]; } while (d[i]); puts(d); putc(' ');
            for (p = s, q = d; (*q = *p) != 0; ++p, ++q) { } puts(d); putc(' ');
            n = strlen(s); for (i = 0; i < n; i++) d[n - 1 - i] = s[i]; puts(d); putc(' ');
            p = d; q = s + 1; while (*q) *p++ = *q++; *p = '\0'; puts(d); putc(' ');
            for (p = d + 2; p < d + 6; p++) *p = p[-2]; d[0] = d[2] = d[4] = 'a'; d[1] = d[3] = d[5] = 'b'; d[6] = 0; puts(d); putc(' ');
            """);
    }

    [Fact]
    public void Long_functions_with_many_locals()
    {
        Expect("5050 36 1 74 ", """
            int box(int x0, int y0, int x1, int y1, int cx, int cy, int r, int w) {
                int x, y, hits = 0, left = x0 < cx - r ? cx - r : x0, right = x1 > cx + r ? cx + r : x1, top = y0 < cy - r ? cy - r : y0, bottom = y1 > cy + r ? cy + r : y1;
                for (y = top; y <= bottom; y++) { int dy = y - cy; for (x = left; x <= right; x++) { int dx = x - cx; if (dx * dx + dy * dy <= r * r + w) hits++; } } return hits;
            }
            """, """
            int a = 1, b = 2, c = 3, d = 4, e = 5, f = 6, g = 7, h = 8, i, s = 0;
            for (i = 1; i <= 100; i++) { s += i; { int t = a; a = b; b = c; c = d; d = e; e = f; f = g; g = h; h = t; } } show(s); show(a + b + c + d + e + f + g + h); show(d == 8 && h == 4 && a == 5);
            show(box(-10, -10, 3, 10, 0, 0, 5, 0) + 1);
            """);
    }

    [Fact]
    public void Drawing_lines_with_integer_steps()
    {
        Expect("0,0 1,0 2,1 3,1 4,2 5,2 |3,3 2,2 1,1 0,0 |", """
            void point(int x, int y) { putn(x); putc(','); putn(y); putc(' '); } int abs(int n) { return n < 0 ? -n : n; }
            void line(int x0, int y0, int x1, int y1) { int dx = abs(x1 - x0), dy = -abs(y1 - y0), sx = x1 <=> x0, sy = y1 <=> y0, e = dx + dy; for (;;) { point(x0, y0); if (x0 == x1 && y0 == y1) break; int t = 2 * e; if (t >= dy) { e += dy; x0 += sx; } if (t <= dx) { e += dx; y0 += sy; } } putc('|'); }
            """, "line(0, 0, 5, 2); line(3, 3, 0, 0);");
    }

    [Fact]
    public void Date_arithmetic()
    {
        Expect("1 1 366 59 6 ", """
            int leap(int y) { return y % 4 == 0 && y % 100 != 0 || y % 400 == 0; }
            int length(int y, int m) { static char days[] = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 }; return days[m - 1] + (m == 2 && leap(y)); }
            int of(int y, int m, int d) { while (--m) d += length(y, m); return d; }
            int weekday(int y, int m, int d) { static int t[] = { 0, 3, 2, 5, 0, 3, 5, 1, 4, 6, 2, 4 }; y -= m < 3; return (y + y / 4 - y / 100 + y / 400 + t[m - 1] + d) % 7; }
            """, "show(leap(2000)); show(!leap(1900)); show(of(2024, 12, 31)); show(of(2023, 2, 28)); show(weekday(2026, 1, 3));");
    }

    [Fact]
    public void Kernel_style_system_call_table()
    {
        Expect("12 -1 7 0 5 ", """
            int s_add(int a, int b) { return a + b; } int s_neg(int a) { return -a; } int s_peek(int *p) { return *p; } int s_poke(int *p, int v) { *p = v; return 0; }
            int (*calls[])() = { 0, s_add, s_neg, s_peek, s_poke };
            #define COUNT (sizeof(calls) / sizeof(*calls))
            struct registers { int a, b, c, d, e; };
            void dispatch(struct registers *r) { if (r->a <= 0 || r->a >= COUNT || !calls[r->a]) { r->a = -1; return; } r->a = calls[r->a](r->b, r->c, r->d, r->e); }
            int call(int n, int b, int c) { struct registers r; r.a = n; r.b = b; r.c = c; dispatch(&r); return r.a; }
            """, "int cell = 7; show(call(1, 5, 7)); show(call(9, 0, 0)); show(call(3, (int)&cell, 0)); show(call(4, (int)&cell, 5)); show(cell);");
    }

    [Fact]
    public void Nested_macros_of_a_header()
    {
        Expect("6 3 ok v_12 9 <a b> 3 ", """
            #define STR(x) #x
            #define XSTR(x) STR(x)
            #define CAT(a, b) a##b
            #define XCAT(a, b) CAT(a, b)
            #define VERSION 12
            #define FOR(i, n) for (int i = 0; i < (n); i++)
            #define MIN(a, b) ((a) < (b) ? (a) : (b))
            #define LOG(x) do { if (x) puts("ok "); else puts("no "); } while (0)
            #define ID(x) x
            #define LIST(X) X(1) X(2) X(3)
            #define PLUS(n) + n
            #define f(x) (g(x) + 1)
            #define g(x) (f(x))
            int (f)(int n) { return n * 2; }
            """, """
            show(0 LIST(PLUS)); show(MIN(MIN(9, 3), MIN(5, 4))); if (1) LOG(ID(ID(1))); else puts("bad"); puts("v_" XSTR(VERSION) " ");
            int n = 0; FOR(XCAT(k, VERSION), 9) n++; show(n); puts(STR(<a   b>) " "); show((f)(1) + 1);
            """);
    }

    [Fact]
    public void Deep_recursion_and_mutual_recursion()
    {
        Expect("125 1 7 3 2 1 ", """
            int odd(int n); int even(int n) { return n == 0 ? 1 : odd(n - 1); } int odd(int n) { return n == 0 ? 0 : even(n - 1); }
            int ackermann(int m, int n) { if (!m) return n + 1; if (!n) return ackermann(m - 1, 1); return ackermann(m - 1, ackermann(m, n - 1)); }
            int moves; void hanoi(int n, int a, int b, int c) { if (n) { hanoi(n - 1, a, c, b); moves++; hanoi(n - 1, c, b, a); } }
            void down(int n) { if (n > 0) { show(n); down(n - 1); } }
            """, "show(ackermann(3, 4)); show(even(100)); hanoi(3, 1, 2, 3); show(moves); down(3);");
    }

    [Fact]
    public void Text_wrapping_and_searching()
    {
        Expect("the quick/brown fox/jumps/|16 -1 2|", """
            void wrap(char *s, int width) { int col = 0; while (*s) { char *e = s; while (*e && *e != ' ') e++; if (col && col + 1 + (e - s) > width) { putc('/'); col = 0; } if (col) { putc(' '); col++; } while (s < e) { putc(*s++); col++; } while (*s == ' ') s++; } putc('/'); }
            int index(char *s, char *t) { int i, j; for (i = 0; s[i]; i++) { for (j = 0; t[j] && s[i + j] == t[j]; j++) ; if (!t[j]) return i; } return -1; }
            int replace(char *s, int from, int to) { int n = 0; do { if (*s == from) { *s = to; n++; } } while (*s++); return n; }
            """, """char b[30]; wrap("the quick brown fox jumps", 9); putc('|'); strcpy(b, "the quick brown fox"); show(index(b, "fox")); show(index(b, "cat")); putn(replace(b, 'o', '0')); putc('|');""");
    }

    [Fact]
    public void Local_types_shadowing_and_statics()
    {
        Expect("3 1 4 10 20 8 2 ", """
            int n = 3; typedef int size; extern int later; int counter(int reset) { static int n = 7; if (reset) n = 0; return ++n; }
            """, """
            show(n); { int n = 1; show(n); } { typedef char size; struct n { size a[4]; }; show(sizeof(struct n)); }
            enum { A = 10, B = A * 2 }; show(A); show(B); show(counter(0)); counter(1); show(counter(0) + later);
            """ + "\nreturn 0; } int later = 0; int unused_main() { ");
    }
}
