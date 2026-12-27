/* visit.c - where the user goes: links, forms, back and forward, bookmarks, saving. The rules for pages of strangers are
   here and in url.c: they cannot lead to files of this computer, nothing is written before the user has said where, and
   nothing is fetched before the user has asked for it. */
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <stdio.h>
#include <errno.h>
#include <tools.h>
#include "page.h"

#define SOURCE_MOST 200000             /* characters of a page */
#define SPARE       60000              /* trytes that others need while a page is loaded */

static int picture_here(int at, int *wide, int *high);
#define PLACES      27                 /* to go back to */
#define KEPT_MOST   60000              /* trytes of pages that are kept, so that going back is quick */
#define DATA_MOST   20000              /* what a form may send */
#define VALUE_MOST  4900               /* one value of it */
#define ASK_MOST    240                /* a text for ui_ask */
#define INCOMPLETE  -99                /* an error of write_all: the connection broke off */
#define MARKS       "C:\\BOOKMARK.HTM"

struct page page;
struct answer now;
int page_width = 77;
int page_early;
int top;
int chosen = -1;
char say[SAY_MOST];

/* Where the user has been. Places on the same page have the same `visit`. */
struct place {
    int  visit;
    char *url;
    char *form;                        /* what was sent to url, or NULL. Not when a redirect has made a GET of it: then url is another place */
    char *from;                        /* the page with this form */
    int  secret;                       /* there is a password in it */
    char part[PART_MOST];
    int  top;
    int  chosen;
    char *source;                      /* the page, or NULL: it has to be fetched again */
    int  size;
    int  plain;
    int  flags;
    int  code;
    char word[61];
};
static struct place places[PLACES];
static int place_count;
static int here = -1;
static int visits;
static int source_shown;               /* the page is HTML and we show that */
static int sends_secret;               /* the form that is being sent has a password in it */

/* --- words --- */

static int tell(const char *title, const char *text)
{
    ui_ask(title, text, "&OK");
    return 0;
}

static int no_memory(void)
{
    return tell("Problem", "There is not enough memory.");
}

static int local(void)
{
    return url_kind(now.url) == URL_FILE;
}

int chosen_kind(void)
{
    return chosen >= 0 && chosen < page.spot_count ? page.spots[chosen].kind : -1;
}

/* Why an address cannot be used. `ref` is how the page or the user has written it. */
static int refuse(int kind, const char *ref)
{
    char shown[62];
    char text[ASK_MOST];
    if (kind == URL_FORBIDDEN) {
        return tell("Not allowed", "This leads to a file of this computer.\nA page of the network may not do that.");
    }
    if (kind == URL_LONG) {
        return tell("Problem", "This address is too long.");
    }
    strlcpy(shown, ref, sizeof(shown));
    clean_text(shown);
    snprintf(text, sizeof(text), kind == URL_FOREIGN ? "BROWSE cannot go to\n%s\nIt knows http and files."
        : "This is not an address:\n%s", shown);
    return tell("Problem", text);
}

/* --- fetching --- */

/* So many characters may a page have now. */
static int source_room(void)
{
    struct meminfo m;
    int most;
    dos_meminfo(&m);
    most = (m.largest - SPARE) / 2;    /* its lines need about as much again */
    return most > SOURCE_MOST ? SOURCE_MOST : most;
}

static void drop(struct place *p)
{
    free(p->source);
    p->source = NULL;
}

/* Of the pages that are kept, those go first that are farthest away. */
static void drop_some(int most)
{
    while (1) {
        int all = 0;
        int far = -1;
        for (int i = 0; i < place_count; i++) {
            if (places[i].source) {
                all += places[i].size;
                far = far < 0 || abs(i - here) > abs(far - here) ? i : far;
            }
        }
        if (all <= most) {
            return;
        }
        drop(&places[far]);
    }
}

struct loaded {
    char *source;
    int size;
    int plain;
    int flags;
};

static struct answer next;             /* the page that is on its way */

/* No text: a 0, or many control characters. */
static int looks_binary(const char *text, int count)
{
    int strange = 0;
    for (int i = 0; i < count && i < 1000; i++) {
        if (text[i] <= 0) {
            return 1;
        }
        strange += text[i] < 9;
    }
    return strange > 9;
}

static int looks_like_html(const char *text, int count)
{
    int i = 0;
    while (i < count && text[i] <= ' ') {
        i++;
    }
    i += count - i > 3 && text[i] == 0xEF ? 3 : 0;
    return i + 1 < count && text[i] == '<' && (text[i + 1] == '!' || text[i + 1] < 128 && isalpha(text[i + 1]));
}

static int read_file(struct loaded *l)
{
    struct dirent entry;
    char text[ASK_MOST];
    int most = source_room();
    int bytes = 1;
    FILE *f = NULL;
    int result = dos_stat(next.url, &entry);
    const char *end = path_extension(next.url);
    if (result >= 0 && path_isdir(next.url)) {
        return tell("Problem", "This is a directory and not a page.");
    }
    if (result >= 0 && most > 0) {
        f = fopen(next.url, "r");
        l->source = malloc((entry.size < most ? entry.size : most) + 1);
    }
    if (f == NULL || l->source == NULL) {
        snprintf(text, sizeof(text), "%.100s\ncannot be shown: %s.", next.url, result < 0 ? strerror(result) : f ? "there is not enough memory" : "it cannot be opened");
        if (f) {
            fclose(f);
        }
        free(l->source);
        return tell("Problem", text);
    }
    l->size = fread(l->source, 1, entry.size < most ? entry.size : most, f);
    fclose(f);
    l->flags = entry.size > most ? P_CUT : 0;
    if (looks_binary(l->source, l->size)) {
        free(l->source);
        return tell("Problem", "This file is not a page and not a text.");
    }
    for (int i = 0; i < l->size && bytes; i++) {
        bytes = l->source[i] >= 0 && l->source[i] < 256;
    }
    if (bytes) {                       /* it may have come from another system, as UTF-8 */
        l->size = to_letters(l->source, l->size, "", 0);
    }
    l->plain = strnicmp(end, ".HT", 3) != 0 && stricmp(end, ".XHTML") != 0;
    next.code = 0;
    next.word[0] = 0;
    return 1;
}

/* A file for what comes. It gets its name when all is there. */
static int write_all(const char *path, const char *text, int size, int stream)
{
    char spare[PATH_MAX];
    char *b = stream ? malloc(2000) : NULL;
    FILE *f;
    int error = tool_sparename(path, spare);
    int count;
    if (stream && b == NULL) {
        return E_NOMEM;
    }
    f = error < 0 ? NULL : fopen(spare, "w");
    if (f == NULL) {
        free(b);
        return error < 0 ? error : errno;
    }
    if (stream) {
        while (error == 0 && (count = http_read(&next, b, 2000)) > 0) {
            ui_wait("Saving", next.taken, next.length);
            if (fwrite(b, 1, count, f) != count) {
                error = errno ? errno : E_DISKFULL;
            }
        }
    } else if (fwrite(text, 1, size, f) != size) {
        error = errno ? errno : E_DISKFULL;
    }
    if (fclose(f) != 0 && error == 0) {
        error = errno ? errno : E_DISKFULL;
    }
    if (error == 0 && stream && next.how) {
        error = next.how == P_STOPPED ? E_INTR : INCOMPLETE;
    }
    if (error == 0) {
        error = dos_replace(spare, path);
    }
    if (error < 0) {
        dos_delete(spare);
    }
    free(b);
    return error < 0 ? error : 0;
}

static int written(const char *path, int error, int count)
{
    char text[ASK_MOST];
    if (error == 0) {
        snprintf(say, sizeof(say), "%.60s is written: %d characters.", path, count);
        return 1;
    }
    snprintf(text, sizeof(text), "%.100s\nis not written: %s.", path, error == E_INTR ? "you have stopped it"
        : error == INCOMPLETE ? "the connection has broken off" : strerror(error));
    return tell("Problem", text);
}

/* A plain name for a file, from what an address has behind its last slash. */
static void propose(char *name, const char *url, int html)
{
    const char *p = strchr(url, ':');
    const char *from;
    const char *dot = NULL;
    char full[PATH_MAX];
    int length = 0;
    p = p ? p + 3 : url;
    p += strcspn(p, "/");              /* behind the name of the server */
    from = p;
    while (*p && *p != '?') {
        if (*p == '/') {
            from = p + 1;
            dot = NULL;
        }
        dot = *p == '.' ? p : dot;
        p++;
    }
    for (const char *q = from; q < p && q != dot && length < 11; q++) {
        if (*q < 128 && (isalnum(*q) || (*q == '-' || *q == '_') && length > 0)) {
            name[length++] = toupper(*q);
        }
    }
    name[length] = 0;
    if (length == 0) {
        strcpy(name, "PAGE");
        length = 4;
    }
    if (html) {
        strcpy(name + length, ".HTM");
    } else if (dot) {
        int most = length + 5;
        name[length++] = '.';
        while (++dot < p && length < most) {
            if (*dot < 128 && isalnum(*dot)) {
                name[length++] = toupper(*dot);
            }
        }
        name[length - (name[length - 1] == '.')] = 0;
    }
    if (!path_inside("C:\\", name, full)) {        /* CON, NUL and the like */
        strcpy(name, "PAGE.HTM");
    }
}

/* The answer is no page. It can go to a file, when the user wants that. */
static int offer_to_save(void)
{
    char path[PATH_MAX];
    char text[ASK_MOST];
    char place[PLACE_MOST];
    char many[31] = "";
    if (next.length >= 0) {
        sprintf(many, " with %d bytes", next.length);
    }
    snprintf(text, sizeof(text), "What %s has sent is no page.\nIt is %s%s.\nSave it in a file?", url_place(place, next.url),
        next.kind[0] ? next.kind : "something unknown", many);
    if (ui_ask("Not a page", text, "&Save|&Cancel") != 0) {
        return 0;
    }
    propose(path, next.url, 0);
    if (ui_name(path, "Save")) {
        int error = write_all(path, NULL, 0, 1);
        written(path, error, next.taken);
    }
    return 0;
}

/* The answer as characters. */
static int read_answer(struct loaded *l, int any)
{
    char what[PLACE_MOST + 20];
    char place[PLACE_MOST];
    int most = source_room();
    int room = next.length >= 0 && next.length < most ? next.length : most < 6561 ? most : 6561;
    int count;
    int html = strcmp(next.kind, "text/html") == 0 || strcmp(next.kind, "application/xhtml+xml") == 0;
    int text = html || strncmp(next.kind, "text/", 5) == 0 || strstr(next.kind, "json") || strstr(next.kind, "xml")
        || strcmp(next.kind, "application/javascript") == 0;
    l->source = NULL;
    l->size = 0;
    if (!text && next.kind[0]) {
        return any ? 2 : offer_to_save();
    }
    if (most < 1000 || (l->source = malloc(room + 1)) == NULL) {
        return no_memory();
    }
    sprintf(what, "Loading from %s", url_place(place, next.url));
    ui_wait(what, 0, next.length);
    while (1) {
        if (l->size == room) {
            char *more = NULL;
            int bigger = room * 2 < most ? room * 2 : most;
            if (room < most && next.taken != next.length) {
                more = realloc(l->source, bigger + 1);
            }
            if (more) {
                l->source = more;
                room = bigger;
            }
        }
        if (l->size == room) {         /* full. Is there more? */
            char one[1];
            l->flags = http_read(&next, one, 1) > 0 ? P_CUT : 0;
            break;
        }
        count = http_read(&next, l->source + l->size, room - l->size);
        if (count == 0) {
            break;
        }
        l->size += count;
        ui_wait(what, next.taken, next.length);
    }
    l->flags += next.how;
    if (next.kind[0] == 0) {
        html = looks_like_html(l->source, l->size);
        if (!html && looks_binary(l->source, l->size)) {
            free(l->source);
            l->source = NULL;
            return tell("Problem", "The server does not say what this is, and it is no page and no text.");
        }
    }
    l->size = to_letters(l->source, l->size, next.charset, html);
    l->plain = !html;
    return 1;
}

/* Fetches what `next` will be. 0: nothing has changed, and the user knows why. */
static int load(struct loaded *l, const char *url, const char *part, const char *form)
{
    int result;
    memset(l, 0, sizeof(struct loaded));
    say[0] = 0;
    next.posted = 0;
    if (source_room() < SOURCE_MOST / 2) {
        drop_some(0);
    }
    if (url_kind(url) == URL_FILE) {
        strlcpy(next.url, url, URL_MOST);
        strlcpy(next.part, part, PART_MOST);
        return read_file(l);
    }
    result = http_open(&next, url, part, form);
    if (!result) {
        if (next.how == P_STOPPED) {
            strcpy(say, "Stopped.");
        } else {
            tell("The page does not come", next.why);
        }
    } else {
        result = read_answer(l, 0);
        if (result && l->size == 0 && next.code / 100 != 2) {
            snprintf(say, sizeof(say), "The server says: %d %s", next.code, next.word);
        }
    }
    http_close();
    return result;
}

/* --- the page and the places --- */

static void keep_place(void)
{
    if (here >= 0) {
        places[here].top = top;
        places[here].chosen = chosen;
    }
}

/* The page goes into the place it belongs to. */
static void put_away(void)
{
    struct place *p;
    page_free(&page);
    if (here < 0) {                    /* the first page has no place yet. 2026-12-26: its address was taken before this was asked */
        free(page.source);
    } else {
        p = &places[here];
        drop(p);
        p->source = page.source;
        p->size = page.size;
        p->plain = page.plain && !source_shown;
        p->flags = page.flags - has_flag(page.flags, P_SPOTS) * P_SPOTS;
        p->code = now.code;
        strcpy(p->word, now.word);
    }
    page.source = NULL;
    source_shown = 0;
}

static void set_top(int line)
{
    top = line < 0 ? 0 : line >= page.count ? page.count - 1 : line;
    top = top < 0 ? 0 : top;
}

static void go_to_part(const char *part)
{
    int line = *part ? page_part(&page, part) : 0;
    set_top(line);
    chosen = -1;
    if (line < 0) {
        snprintf(say, sizeof(say), "The page has no place with the name %s.", part);
    }
}

/* The page that has been loaded gets lines. */
static void show(int first)
{
    page.early = first && now.part[0] == 0 ? page_early : 0;
    top = 0;
    chosen = -1;
    page.size_of = picture_here;
    page_layout(&page, page_width);
}

static void take(struct loaded *l)
{
    page.source = l->source;
    page.size = l->size;
    page.plain = l->plain;
    page.flags = l->flags;
    memcpy(&now, &next, sizeof(now));
    clean_text(now.part);
    if (now.code / 100 != 2 && now.code) {
        snprintf(say, sizeof(say), "The server says: %d %s", now.code, now.word);
    }
}

static void forget_place(int index)
{
    struct place *p = &places[index];
    free(p->url);
    free(p->form);
    free(p->from);
    drop(p);
    memmove(p, p + 1, (place_count - index - 1) * sizeof(struct place));
    place_count--;
    memset(&places[place_count], 0, sizeof(struct place));
}

/* A new place behind this one; all that were there are gone. 0: no memory, then there is just no way back. */
static void add_place(const char *form, const char *from, int secret, int visit)
{
    struct place *p;
    while (place_count > here + 1) {
        forget_place(place_count - 1);
    }
    if (place_count == PLACES) {
        forget_place(0);
        here--;
    }
    p = &places[place_count];
    memset(p, 0, sizeof(struct place));
    p->url = strdup(now.url);
    p->form = form ? strdup(form) : NULL;
    p->from = form && from ? strdup(from) : NULL;
    p->secret = secret;
    p->visit = visit;
    p->chosen = -1;
    strcpy(p->part, now.part);
    here = place_count++;
}

/* A place was asked for once more. Redirects may have led elsewhere this time, and a POST may have become a GET: then what
   the form contains is forgotten, so that it never goes to a place the user has not agreed to. */
static void renew_places(int visit)
{
    for (int i = 0; i < place_count; i++) {
        struct place *p = &places[i];
        char *url;
        if (p->visit != visit) {
            continue;
        }
        url = strdup(now.url);
        if (!now.posted || url == NULL) {
            free(p->form);
            p->form = NULL;
        }
        if (url) {
            free(p->url);
            p->url = url;
        }
    }
}

int visit(const char *url, const char *part, const char *form)
{
    struct loaded l;
    char *from = NULL;
    if (form == NULL && here >= 0 && *part && strcmp(url, now.url) == 0) {     /* only another place on this page */
        keep_place();
        say[0] = 0;
        strlcpy(now.part, part, PART_MOST);
        go_to_part(now.part);
        add_place(places[here].form, places[here].from, places[here].secret, places[here].visit);
        return 1;
    }
    if (!load(&l, url, part, form)) {
        return 0;
    }
    if (next.posted) {
        from = strdup(now.url);
    }
    keep_place();
    put_away();
    take(&l);
    /* 2026-12-26: was add_place(form, ++visits). A form that a redirect had turned into a GET was kept with the address of
       the redirect, and Reload sent it there. */
    add_place(from ? form : NULL, from, sends_secret, ++visits);
    free(from);
    drop_some(KEPT_MOST);
    show(1);
    if (now.part[0]) {
        go_to_part(now.part);
    }
    return 1;
}

int visit_can(int step)
{
    return here + step >= 0 && here + step < place_count;
}

static int may_send(const char *url, const char *from, int secret);

/* Before a form goes out again the user is asked the same as before the first time. */
static int may_repeat(struct place *p)
{
    return ui_ask("Send again", "This page is the answer to a form.\nSend the form once more?", "&Send|&Cancel") == 0
        && may_send(p->url, p->from ? p->from : "", p->secret);
}

int visit_back(int step)
{
    struct place *p;
    struct loaded l;
    int to = here + step;
    int fetched = 0;
    if (!visit_can(step)) {
        return 0;
    }
    p = &places[to];
    if (p->visit != places[here].visit) {
        if (p->source) {
            l.source = p->source;
            l.size = p->size;
            l.plain = p->plain;
            l.flags = p->flags;
            p->source = NULL;
            strcpy(next.url, p->url);
            strcpy(next.word, p->word);
            next.code = p->code;
            say[0] = 0;
        } else if (p->form && !may_repeat(p) || !load(&l, p->url, p->part, p->form)) {
            return 0;
        } else {
            fetched = 1;
        }
        strcpy(next.part, p->part);
        keep_place();
        put_away();
        take(&l);
        here = to;
        if (fetched) {
            renew_places(p->visit);
        }
        drop_some(KEPT_MOST);
        show(p->top == 0);
    } else {
        keep_place();
        here = to;
        say[0] = 0;
        strcpy(now.part, p->part);
    }
    set_top(p->top);
    chosen = p->chosen < page.spot_count ? p->chosen : -1;
    return 1;
}

int visit_again(void)
{
    struct loaded l;
    int line = top;
    struct place *p;
    if (here < 0) {
        return 0;
    }
    p = &places[here];
    if (p->form && !may_repeat(p) || !load(&l, p->url, now.part, p->form)) {
        return 0;
    }
    page_free(&page);
    free(page.source);
    source_shown = 0;
    take(&l);
    renew_places(p->visit);
    for (int i = 0; i < place_count; i++) {        /* what is kept of it is old now */
        if (places[i].visit == p->visit) {
            drop(&places[i]);
        }
    }
    show(line == 0);
    set_top(line);
    return 1;
}

int visit_start(const char *url, const char *part)
{
    return visit(url, part, NULL);
}

int visit_typed(const char *text)
{
    char *url = malloc(URL_MOST);
    char part[PART_MOST];
    int result = 0;
    int kind;
    if (url == NULL) {
        return no_memory();
    }
    kind = url_typed(url, part, text);
    if (kind == URL_FILE || kind == URL_HTTP || kind == URL_HTTPS) {
        result = visit(url, part, NULL);
    } else {
        refuse(kind, text);
    }
    free(url);
    return result;
}

void visit_layout(int width)
{
    int at = page.count > 0 ? page.lines[top].at : 0;
    int first = top == 0;
    int spot = chosen_kind() < 0 ? -1 : chosen;
    int tag = spot < 0 ? 0 : page.spots[spot].at;
    page_width = width;
    if (page.source) {
        chosen = -1;                   /* the first lines may be shown while there are few spots */
        page.early = first ? page_early : 0;
        page.size_of = picture_here;
        page_layout(&page, width);
        set_top(first ? 0 : page_line_at(&page, at));
        /* 2026-12-26: was the same number again. A cell that is cut at another place has more or fewer links. */
        for (int i = 0; spot >= 0 && i < page.spot_count; i++) {
            if (page.spots[i].at == tag) {
                chosen = i;
                break;
            }
        }
    }
}

int visit_shows_source(void)
{
    return source_shown;
}

void visit_source(void)
{
    int at = page.count > 0 && top > 0 ? page.lines[top].at : 0;
    if (page.source == NULL || page.plain && !source_shown) {
        strcpy(say, "This is all: the page has no HTML.");
        return;
    }
    source_shown = !source_shown;
    page.plain = source_shown;
    chosen = -1;
    page.early = top > 0 ? 0 : page_early;
    page_layout(&page, page_width);
    set_top(at ? page_line_at(&page, at) : 0);
    say[0] = 0;
}

/* --- links --- */

/* What `ref` means here, with <base> looked at. */
static int resolve(char *url, char *part, const char *ref)
{
    char *base = malloc(URL_MOST + 1);
    int kind = URL_BAD;
    if (base == NULL) {
        return URL_BAD;
    }
    strcpy(url, now.url);
    if (page.base >= 0 && tag_value(&page, page.base, "href", base, URL_MOST) > 0) {
        kind = url_resolve(url, part, now.url, base);
        if (kind != URL_FILE && kind != URL_HTTP && kind != URL_HTTPS) {
            strcpy(url, now.url);
        }
    }
    strcpy(base, url);
    if (*ref == '#') {                 /* a place on this page, whatever <base> says */
        strcpy(base, now.url);
    }
    kind = url_resolve(url, part, base, ref);
    free(base);
    return kind;
}

/* The address as the page has written it: 0 when it is too long or there is none. A picture inside a link leads to where
   the link leads. */
static int written_target(int spot, char *ref)
{
    struct spot *s = &page.spots[spot];
    int linked = s->kind == SPOT_PICTURE && s->link > 0;
    int length = tag_value(&page, linked ? s->link - 1 : s->at, s->kind == SPOT_LINK || linked ? "href"
        : s->kind == SPOT_FRAME || s->kind == SPOT_PICTURE ? "src" : "content", ref, URL_MOST);
    if (s->kind == SPOT_ONWARD && length > 0) {
        char *p = stristr(ref, "url");
        p = p ? strchr(p, '=') : NULL;
        if (p == NULL) {
            return 0;
        }
        p++;
        p += strspn(p, " '\"");
        p[strcspn(p, "'\"")] = 0;
        memmove(ref, p, strlen(p) + 1);
    }
    return length >= 0 && length < URL_MOST - 1;
}

int visit_target(int spot, char *url, char *part)
{
    char *ref = malloc(URL_MOST);
    int kind = URL_LONG;
    *url = 0;
    *part = 0;
    if (ref && written_target(spot, ref)) {
        kind = resolve(url, part, ref);
        if (kind == URL_FOREIGN || kind == URL_BAD || kind == URL_FORBIDDEN) {
            strcpy(url, ref);          /* only to be shown */
            clean_text(url);
        }
    }
    free(ref);
    return kind;
}


/* --- pictures ---

   What has been fetched stays in memory while there is room, so that going back or another page with the same picture asks
   nobody again. */

#define KNOWN         60               /* pictures */
#define DOTS_MOST     500000           /* pixels of one while it is unpacked */
#define PICTURE_BYTES 3000000          /* longer ones are cut. A server could go on for ever */
#define ALL_DOTS      1200000          /* pixels of all that are kept */
#define KEEP_WIDE     792              /* they are kept no larger than WEB can show them */
#define KEEP_HIGH     980

struct known {
    int number;                        /* never used twice */
    int used;                          /* when */
    char *url;
    struct image im;
    int wide;                          /* of `dots`, which are made when they are drawn for the first time */
    int high;
    char *dots;
    char why[61];                      /* it could not be shown. Then there is no `im` */
};
static struct known known[KNOWN];
static int known_count;
static int numbers;
static int turn;                       /* counts the uses */
static int kept_dots;
void (*visit_show)(const struct image *im);

static void forget_picture(int i)
{
    struct known *k = &known[i];
    kept_dots -= k->im.width * k->im.height;
    image_free(&k->im);
    free(k->dots);
    free(k->url);
    memmove(k, k + 1, (known_count - i - 1) * sizeof(struct known));
    known_count--;
}

/* Those go first that have not been looked at for the longest time. */
static void make_room(int dots)
{
    struct meminfo m;
    dos_meminfo(&m);
    while (known_count > 0 && (known_count == KNOWN || kept_dots + dots > ALL_DOTS || m.largest < 2 * dots + SPARE)) {
        int oldest = 0;
        for (int i = 1; i < known_count; i++) {
            oldest = known[i].used < known[oldest].used ? i : oldest;
        }
        forget_picture(oldest);
        dos_meminfo(&m);
    }
}

/* The address of the picture with this tag: the kind */
static int picture_url(int at, char *url, char *part)
{
    char *ref = malloc(URL_MOST);
    int kind = URL_BAD;
    int length = ref ? tag_value(&page, at, "src", ref, URL_MOST) : 0;
    *url = 0;
    if (length > 0) {
        kind = length >= URL_MOST - 1 ? URL_LONG : resolve(url, part, ref);
    }
    free(ref);
    return kind;
}

static struct known *find_url(const char *url)
{
    for (int i = 0; i < known_count; i++) {
        if (strcmp(known[i].url, url) == 0) {
            return &known[i];
        }
    }
    return NULL;
}

static struct known *find_tag(int at)
{
    char *url;
    char part[PART_MOST];
    struct known *k = NULL;
    int kind;
    if (known_count == 0 || (url = malloc(URL_MOST)) == NULL) {
        return NULL;
    }
    kind = picture_url(at, url, part);
    if (kind == URL_FILE || kind == URL_HTTP || kind == URL_HTTPS) {
        k = find_url(url);
    }
    free(url);
    return k;
}

static int picture_here(int at, int *wide, int *high)
{
    struct known *k = find_tag(at);
    if (k == NULL || k->im.dots == NULL) {
        return 0;
    }
    *wide = k->im.full_width;
    *high = k->im.full_height;
    return 1;
}

/* What has been fetched for this spot, or NULL. A page may show many, so the spot remembers which one it is. */
static struct known *of_spot(struct spot *s)
{
    struct known *k;
    if (s->shown == 0) {
        k = find_tag(s->at);
        s->shown = k ? k->number : -1;
        return k;
    }
    for (int i = 0; i < known_count && s->shown > 0; i++) {
        if (known[i].number == s->shown) {
            return &known[i];
        }
    }
    return NULL;
}

const char *visit_dots(int spot)
{
    static struct image_colors colors;
    struct spot *s = &page.spots[spot];
    struct known *k = of_spot(s);
    struct image small;
    if (k == NULL || k->im.dots == NULL || s->rows == 0) {
        return NULL;
    }
    k->used = ++turn;
    if (k->dots && k->wide == s->wide && k->high == s->high) {
        return k->dots;
    }
    free(k->dots);
    k->dots = malloc((s->wide + 2) / 3 * s->high);
    if (k->dots == NULL || image_copy(&small, &k->im) != 1) {
        free(k->dots);
        k->dots = NULL;
        return NULL;
    }
    image_paint(&colors);
    if (image_resize(&small, s->wide, s->high) != 1 || image_dots(&small, &colors, IMAGE_PATTERN, k->dots) != 1) {
        free(k->dots);
        k->dots = NULL;
    }
    image_free(&small);
    k->wide = s->wide;
    k->high = s->high;
    return k->dots;
}

static int read_net(void *what, char *to, int most)
{
    int count;
    if (next.taken > PICTURE_BYTES) {
        return 0;
    }
    count = http_read(&next, to, most);
    ui_wait(what, next.taken, next.length);
    return count;
}

static int file_taken;
static int file_stopped;

static int read_disk(void *file, char *to, int most)
{
    int count;
    ui_wait("Reading a picture", file_taken, -1);
    if (file_stopped || ui_stop()) {
        file_stopped = 1;
        return 0;
    }
    count = dos_read(*(int *)file, to, most);
    file_taken += count > 0 ? count : 0;
    return count;
}

/* Fetches it. 1: it is here now, 0: not, and known[].why says why; -1: the user has stopped it */
static int fetch_picture(const char *url)
{
    struct known *k;
    struct image im;
    char why[61] = "";
    char what[PLACE_MOST + 20];
    char place[PLACE_MOST];
    int most;
    int result = 0;
    memset(&im, 0, sizeof(im));
    make_room(ALL_DOTS / 3);
    most = image_most();
    most = most < DOTS_MOST ? most : DOTS_MOST;
    if (url_kind(url) == URL_FILE) {
        int file = dos_open(url, O_READ);
        file_taken = 0;
        file_stopped = 0;
        result = file;
        if (file >= 0) {
            result = image_read(&im, read_disk, &file, most, IMAGE_WHITE);
            dos_close(file);
        }
        if (file_stopped) {
            image_free(&im);
            return -1;
        }
    } else if (!http_open(&next, url, "", NULL)) {
        http_close();
        if (next.how == P_STOPPED) {
            return -1;
        }
        strlcpy(why, next.why, sizeof(why));
    } else if (next.code != 200) {
        snprintf(why, sizeof(why), "the server says %d %s", next.code, next.word);
        http_close();
    } else {
        sprintf(what, "A picture from %s", url_place(place, next.url));
        result = image_read(&im, read_net, what, most, IMAGE_WHITE);
        http_close();
        if (next.how == P_STOPPED) {
            image_free(&im);
            return -1;
        }
    }
    if (result == 1) {
        int wide = im.width;
        int high = im.height;
        image_fit(&wide, &high, KEEP_WIDE, KEEP_HIGH);
        result = image_resize(&im, wide, high);
    }
    if (result != 1) {
        image_free(&im);
        if (why[0] == 0) {
            strlcpy(why, image_error(result), sizeof(why));
        }
    }
    make_room(im.width * im.height);
    k = &known[known_count];
    memset(k, 0, sizeof(struct known));
    k->url = strdup(url);
    if (k->url == NULL) {
        image_free(&im);
        return 0;
    }
    known_count++;
    k->number = ++numbers;
    k->used = ++turn;
    k->im = im;
    kept_dots += im.width * im.height;
    clean_text(why);
    strcpy(k->why, why);
    return result == 1;
}

/* A line for the user when it is not here */
static void say_why(const char *url)
{
    struct known *k = find_url(url);
    char shown[61];
    snprintf(say, sizeof(say), "%s cannot be shown: %s", url_short(shown, url, 60), k ? k->why : "there is not enough memory");
}

/* The page has other pictures than before. */
static void place_again(int sizes)
{
    for (int i = 0; i < page.spot_count; i++) {
        page.spots[i].shown = 0;
    }
    if (sizes) {
        char said[SAY_MOST];
        strcpy(said, say);
        visit_layout(page_width);
        strcpy(say, said);
    }
}

/* Enter or a click on one that is in no link */
static int one_picture(int spot)
{
    char *url = malloc(URL_MOST);
    char part[PART_MOST];
    int at = page.spots[spot].at;
    int sizes = page.spots[spot].rows == 0;
    struct known *k;
    int kind;
    int result = 0;
    if (url == NULL) {
        return no_memory();
    }
    kind = picture_url(at, url, part);
    if (kind != URL_FILE && kind != URL_HTTP && kind != URL_HTTPS) {
        refuse(kind, *url ? url : "a picture without an address");
        free(url);
        return 0;
    }
    k = find_url(url);
    if (k && k->im.dots == NULL) {     /* it did not work before. Perhaps now */
        forget_picture(k - known);
        k = NULL;
    }
    if (k == NULL) {
        int fetched = fetch_picture(url);
        k = find_url(url);
        if (fetched < 0) {
            strcpy(say, "Stopped.");
        } else if (fetched == 0) {
            say_why(url);
        }
        result = fetched > 0;
    }
    if (k && k->im.dots) {
        snprintf(say, sizeof(say), "A picture of %d x %d pixels%s", k->im.full_width, k->im.full_height, k->im.part ? ". Its end is missing" : "");
        if (visit_show && page.pictures == PICTURES_TEXT) {
            visit_show(&k->im);
        }
    }
    free(url);
    if (result && page.pictures == PICTURES_DOTS) {
        place_again(sizes);
    }
    return result;
}

int visit_pictures(int near)
{
    char *url = malloc(URL_MOST);
    char part[PART_MOST];
    int count = 0;
    int bad = 0;
    int sizes = 0;
    int fetched = 1;
    if (url == NULL || page.pictures != PICTURES_DOTS) {
        free(url);
        return 0;
    }
    for (int i = 0; i < page.spot_count && fetched >= 0; i++) {
        struct spot *s = &page.spots[i];
        int kind;
        if (s->kind != SPOT_PICTURE || s->line < 0) {          /* too small to be seen: it is there only to count the visitors */
            continue;
        }
        kind = picture_url(s->at, url, part);
        if (kind != URL_FILE && kind != URL_HTTP && kind != URL_HTTPS || near && kind != URL_FILE && !url_same_host(url, now.url)) {
            bad += !near;
            continue;
        }
        if (find_url(url)) {
            bad += !near && find_url(url)->im.dots == NULL;
            continue;
        }
        http_stay = near;
        fetched = fetch_picture(url);
        http_stay = 0;
        if (fetched > 0) {
            count++;
            sizes += s->rows == 0;
            for (int k = 0; k < page.spot_count; k++) {
                page.spots[k].shown = 0;
            }
            if (s->rows > 0 && s->line >= top) {
                ui_early();            /* the user can look at those that are here */
            }
        } else if (fetched == 0) {
            bad++;
            say_why(url);
        }
        if (ui_stop()) {
            fetched = -1;
        }
    }
    free(url);
    if (fetched < 0) {
        strcpy(say, "Stopped.");
    } else if (bad > 1) {
        snprintf(say, sizeof(say), "%d pictures cannot be shown. A click on one says why.", bad);
    } else if (bad == 0 && !near) {
        strcpy(say, count ? "" : "There are no other pictures on this page.");
    }
    if (count) {
        place_again(sizes);
    }
    return count > 0;
}

static int follow_link(int spot)
{
    char *url = malloc(URL_MOST);
    char part[PART_MOST];
    int result = 0;
    int kind;
    if (url == NULL) {
        return no_memory();
    }
    kind = visit_target(spot, url, part);
    if (kind != URL_FILE && kind != URL_HTTP && kind != URL_HTTPS) {
        refuse(kind, url);
    } else {
        result = visit(url, part, NULL);
    }
    free(url);
    return result;
}

/* --- forms --- */

struct data { char *text; int used; int room; };

static void put_data(struct data *d, const char *text)
{
    char bytes[3];
    for (; *text; text++) {
        int count = *text == '\n' ? 2 : put_utf8(bytes, *text);
        if (*text == '\n') {
            bytes[0] = '\r';
            bytes[1] = '\n';
        }
        for (int i = 0; i < count; i++) {
            int c = bytes[i];
            if (d->used + 4 > d->room) {
                d->used = d->room;     /* too much: noticed at the end */
                return;
            }
            if (c < 128 && (isalnum(c) || strchr("*-._", c) && c)) {
                d->text[d->used++] = c;
            } else if (c == ' ') {
                d->text[d->used++] = '+';
            } else {
                sprintf(d->text + d->used, "%%%02X", c);
                d->used += 3;
            }
        }
    }
}

/* What the form says, as names and values. button: the one that was pressed, or -1. 0 after a message. */
static int collect(struct data *d, int form, int button, int *secret)
{
    char *value = malloc(VALUE_MOST + 1);
    char name[101];
    int complete = 1;
    if (value == NULL) {
        return no_memory();
    }
    for (int i = 0; i < page.spot_count && complete; i++) {
        struct spot *s = &page.spots[i];
        int length;
        if (s->form != form || s->kind < SPOT_BUTTON || s->kind == SPOT_RESET || s->kind == SPOT_BUTTON && i != button
            || (s->kind == SPOT_CHECK || s->kind == SPOT_RADIO) && !s->on || tag_value(&page, s->at, "disabled", name, 2) >= 0
            || tag_value(&page, s->at, "name", name, sizeof(name)) <= 0) {
            continue;
        }
        length = s->kind == SPOT_BUTTON ? tag_value(&page, s->at, "value", value, VALUE_MOST) : spot_value(&page, i, value, VALUE_MOST);
        if (length < 0) {
            if (s->kind == SPOT_CHOICE) {
                continue;              /* a list without options */
            }
            value[0] = 0;
        }
        complete = length < VALUE_MOST - 1;
        *secret = *secret || s->kind == SPOT_SECRET && length > 0;
        if (d->used && d->used < d->room) {
            d->text[d->used++] = '&';
        }
        put_data(d, name);
        if (d->used < d->room) {
            d->text[d->used++] = '=';
        }
        put_data(d, value);
    }
    free(value);
    if (!complete || d->used >= d->room - 1) {
        return tell("Problem", "The form is longer than BROWSE can send.");
    }
    d->text[d->used] = 0;
    return 1;
}

/* The user sees where it goes, when that may not be what the page looks like. from: the page with the form */
static int may_send(const char *url, const char *from, int secret)
{
    char text[ASK_MOST];
    char place[PLACE_MOST];
    int other = !url_same_host(url, from);
    int open = url_kind(url) == URL_HTTP;
    if (!other && !(open && secret)) {
        return 1;
    }
    snprintf(text, sizeof(text), "%s%s\n%sSend it?", other ? "The form goes to another place:\n" : "The form goes to\n", url_place(place, url),
        open && secret ? "It has a password in it and is not encrypted:\neverybody on the way can read it.\n" : "");
    return ui_ask(other ? "Another place" : "Not encrypted", text, "&Send|&Do not send") == 0;
}

static int form_value(int form, int button, const char *of_button, const char *of_form, char *to, int size)
{
    int length = button >= 0 ? tag_value(&page, page.spots[button].at, of_button, to, size) : -1;
    return length >= 0 ? length : tag_value(&page, form, of_form, to, size);
}

int visit_submit(int form, int button)
{
    struct data d;
    char *url;
    char *ref;
    char part[PART_MOST];
    char method[12];
    int secret = 0;
    int post;
    int kind;
    int result = 0;
    if (form < 0) {
        return tell("Problem", "This belongs to no form, so there is nobody to send it to.");
    }
    for (int i = 0; i < page.spot_count && button < 0; i++) {
        button = page.spots[i].kind == SPOT_BUTTON && page.spots[i].form == form ? i : -1;
    }
    form_value(form, button, "formmethod", "method", method, sizeof(method));
    post = stricmp(method, "post") == 0;
    d.used = 0;
    d.room = DATA_MOST;
    d.text = malloc(DATA_MOST + 2 * URL_MOST);
    if (d.text == NULL) {
        return no_memory();
    }
    url = d.text + DATA_MOST;
    ref = url + URL_MOST;
    kind = form_value(form, button, "formaction", "action", ref, URL_MOST);
    if (kind >= URL_MOST - 1) {
        kind = URL_LONG;
    } else if (kind > 0) {
        kind = resolve(url, part, ref);
    } else {
        strcpy(url, now.url);
        part[0] = 0;
        kind = url_kind(url);
    }
    if (kind == URL_FILE) {
        tell("Problem", "This form goes to no server, but to a file. BROWSE does not send it.");
    } else if (kind != URL_HTTP && kind != URL_HTTPS) {
        refuse(kind, ref);
    } else if (post && form_value(form, button, "formenctype", "enctype", method, sizeof(method)) > 0 && strnicmp(method, "multipart", 9) == 0) {
        tell("Problem", "This form is made for sending files. BROWSE cannot do that.");
    } else if (collect(&d, form, button, &secret) && may_send(url, now.url, secret)) {
        if (post) {
            sends_secret = secret;
            result = visit(url, part, d.text);
            sends_secret = 0;
        } else {
            url[strcspn(url, "?")] = 0;
            if (strlen(url) + d.used + 2 > URL_MOST) {
                tell("Problem", "The form is longer than an address may be.");
            } else {
                strcat(url, "?");
                strcat(url, d.text);
                result = visit(url, part, NULL);
            }
        }
    }
    free(d.text);
    return result;
}

int visit_spot(int spot)
{
    struct spot *s = &page.spots[spot];
    say[0] = 0;
    switch (s->kind) {
    case SPOT_LINK:
    case SPOT_FRAME:
    case SPOT_ONWARD:
        return follow_link(spot);
    case SPOT_PICTURE:
        return s->link ? follow_link(spot) : one_picture(spot);
    case SPOT_BUTTON:
        return visit_submit(s->form, spot);
    case SPOT_RESET:
        page_reset(&page, s->form);
        return 1;
    case SPOT_CHECK:
        spot_choose(&page, spot, !s->on);
        return 1;
    case SPOT_RADIO:
        spot_choose(&page, spot, 1);
        return 1;
    case SPOT_CHOICE:
        return ui_choose(spot);
    }
    return 0;
}

/* --- saving --- */

static char *escaped(char *to, const char *text, int most)
{
    char *p = to;
    for (; *text && p - to < most - 7; text++) {
        const char *name = *text == '&' ? "&amp;" : *text == '<' ? "&lt;" : *text == '>' ? "&gt;" : *text == '"' ? "&quot;" : NULL;
        if (name) {
            strcpy(p, name);
            p += strlen(name);
        } else {
            *p++ = *text;
        }
    }
    *p = 0;
    return to;
}

int visit_save_page(void)
{
    char path[PATH_MAX];
    int html = !page.plain || source_shown;
    int error;
    int extra = 0;
    char *all = NULL;
    if (page.source == NULL) {
        return 0;
    }
    if (local()) {
        strcpy(path, path_name(now.url));
    } else {
        propose(path, now.url, html);
    }
    say[0] = 0;
    if (!ui_name(path, "Save the page")) {
        return 0;
    }
    if (html && !local() && page.base < 0) {       /* so that its links still lead to where they did */
        all = malloc(page.size + 2 * URL_MOST);
        if (all) {
            char *url = malloc(2 * URL_MOST);
            extra = url ? sprintf(all, "<base href=\"%s\">\n", escaped(url, now.url, 2 * URL_MOST - 20)) : 0;
            free(url);
            memcpy(all + extra, page.source, page.size);
        }
    }
    error = write_all(path, all ? all : page.source, page.size + extra, 0);
    free(all);
    if (!written(path, error, page.size + extra)) {
        return 0;
    }
    if (has_flag(page.flags, P_CUT) || has_flag(page.flags, P_BROKEN) || has_flag(page.flags, P_STOPPED)) {
        strlcat(say, " The end of the page is missing.", sizeof(say));
    }
    return 1;
}

int visit_save_target(int spot)
{
    char *url = malloc(URL_MOST);
    char part[PART_MOST];
    char path[PATH_MAX];
    struct loaded l;
    int result = 0;
    int kind;
    say[0] = 0;
    if (url == NULL) {
        return no_memory();
    }
    kind = visit_target(spot, url, part);
    if (kind == URL_FILE) {
        tell("Problem", "This is a file of this computer already.");
    } else if (kind != URL_HTTP && kind != URL_HTTPS) {
        refuse(kind, url);
    } else {
        propose(path, url, strchr(strchr(url, ':') + 3, '/')[1] == 0);
        if (ui_name(path, "Save what the link leads to")) {
            memset(&l, 0, sizeof(l));
            if (!http_open(&next, url, "", NULL)) {
                if (next.how == P_STOPPED) {
                    strcpy(say, "Stopped.");
                } else {
                    tell("The file does not come", next.why);
                }
            } else if (next.code != 200) {
                char text[ASK_MOST];
                snprintf(text, sizeof(text), "The server says: %d %s\nNothing is written.", next.code, next.word);
                tell("The file does not come", text);
            } else {
                kind = read_answer(&l, 1);
                if (kind == 2) {       /* no text: the bytes as they come */
                    kind = write_all(path, NULL, 0, 1);
                    result = written(path, kind, next.taken);
                } else if (kind == 1) {
                    kind = l.flags;
                    result = written(path, has_flag(kind, P_STOPPED) ? E_INTR : has_flag(kind, P_BROKEN) ? INCOMPLETE
                        : write_all(path, l.source, l.size, 0), l.size);
                    if (result && has_flag(kind, P_CUT)) {
                        strlcat(say, " The end is missing: it is too long.", sizeof(say));
                    }
                    free(l.source);
                }
            }
            http_close();
        }
    }
    free(url);
    return result;
}

/* --- bookmarks: a page like others, which can be changed with EDIT --- */

int visit_mark(void)
{
    char *line = malloc(3 * URL_MOST);
    char title[2 * TITLE_MOST];
    int new = !path_exists(MARKS);
    int known = 0;
    int length;
    FILE *f;
    if (line == NULL) {
        return no_memory();
    }
    if (page.source == NULL || strcmp(now.url, MARKS) == 0) {
        free(line);
        return 0;
    }
    strcpy(line, "<li><a href=\"");
    escaped(line + 13, now.url, 2 * URL_MOST);
    if (now.part[0]) {
        strcat(line, "#");
        escaped(line + strlen(line), now.part, 2 * PART_MOST);
    }
    strcat(line, "\">");
    length = strlen(line);
    escaped(title, page.title[0] ? page.title : now.url, sizeof(title));
    sprintf(line + length, "%s</a>\n", title);
    if (!new && (f = fopen(MARKS, "r"))) {
        char *old = malloc(3 * URL_MOST);
        while (old && !known && fgets(old, 3 * URL_MOST, f)) {
            known = strncmp(old, line, length) == 0;
        }
        free(old);
        fclose(f);
    }
    if (known) {
        strcpy(say, "This bookmark is there already.");
    } else {
        f = fopen(MARKS, "a");
        if (f && new) {
            fputs("<title>Bookmarks</title>\n<h1>Bookmarks</h1>\n<p>EDIT " MARKS " changes them: each one is a line.</p>\n<ul>\n", f);
        }
        known = f && fputs(line, f) >= 0;
        if (f && fclose(f) != 0) {
            known = 0;
        }
        if (known) {
            strcpy(say, "The bookmark is in " MARKS ".");
        } else {
            tell("Problem", "The bookmark cannot be written into " MARKS ".");
        }
    }
    free(line);
    return known;
}

int visit_marks(void)
{
    if (!path_exists(MARKS)) {
        return tell("Bookmarks", "There are no bookmarks yet.\nCtrl+D makes one for the page you see.");
    }
    return visit(MARKS, "", NULL);
}

void visit_end(void)
{
    page_free(&page);
    free(page.source);
    page.source = NULL;
    while (known_count > 0) {
        forget_picture(known_count - 1);
    }
    while (place_count > 0) {
        forget_place(place_count - 1);
    }
    here = -1;
    now.url[0] = 0;
}
