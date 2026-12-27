/* view.c - shows and changes pictures: .PIC, the files of Paint, and .PNG, .GIF and .BMP, as other computers write them.
   `picture` has all its colours. What the window shows is made of it as a .PIC in memory, `file`, after every change.
   2026-12-26: was a reader for .BMP with 24 and 32 bits only, which threw the colours away. Now image.h reads. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <gui.h>
#include <image.h>

#define NAME      "View"
#define COLS      76
#define ROWS      22
#define WIDTH     432                  /* of the canvas, as wide as a picture of Paint */
#define HEIGHT    294
#define FIT_H     288                  /* and a picture of Paint is so high */
#define HEADER    6                    /* P I C 1 width height; then three pixels in each tryte, every row begins a new one */
#define SLIDE     5000                 /* milliseconds */
#define UNDOS     9
#define PATTERNS  "*.PIC;*.BMP;*.PNG;*.GIF"

enum { PICTURE = 1, SAY };
/* The numbers are those of the lines of the menu. */
enum { M_OPEN = 1, M_SAVE, M_SAVE_BMP, M_LEAVE = 5, M_NEXT = 7, M_BEFORE, M_SLIDES, M_LARGER = 11, M_SMALLER,
       M_UNDO = 14, M_BRIGHTER = 16, M_DARKER, M_MORE, M_LESS, M_INVERT, M_GREY, M_BLUR = 23, M_SHARPEN, M_EDGES,
       M_RIGHT = 27, M_LEFT, M_MIRROR, M_FLIP, M_SIZE = 32, M_CUT, M_COLORS, M_SPREAD, M_HELP = 37 };

static const char menu[] =
    "&File\n &Open\u{2026}\tCtrl+O\n &Save as .PIC\u{2026}\tCtrl+S\n Save as .&BMP\u{2026}\n -\n L&eave\n"
    "&Picture\n &Next\tPgDn\n &Previous\tPgUp\n &Slide show\tF5\n -\n &Larger\tCtrl+L\n S&maller\tCtrl+K\n"
    "&Change\n &Undo\tCtrl+Z\n -\n &Brighter\tCtrl+B\n &Darker\tCtrl+D\n &More contrast\n &Less contrast\n &Invert\n &Grey\n -\n"
    " Bl&ur\n &Sharpen\n &Edges\n -\n &Right turn\tCtrl+R\n Le&ft turn\n Mi&rror\n U&pside down\n -\n"
    " Si&ze\u{2026}\n &Cut to what is visible\n Fe&wer colours\u{2026}\n Mi&x freely or in squares\n"
    "&Help\n &Help\tF1\n";

static struct image picture;
static struct image before[UNDOS];     /* the pictures before the last changes, the newest one last */
static int undos;
static int how = IMAGE_PATTERN;        /* the colours are mixed */
static char *file;                     /* what is shown, with its header, or NULL */
static int length;
static int width;
static int height;
static int zoom = 1;
static int left;                       /* the part of the picture that is visible, in pixels of the screen */
static int top;
static char origin[60];                /* what is to be said about where the picture came from */
static int slides;
static char path[PATH_MAX];
static int window;

/* --- drawing ----------------------------------------------------------------------------------------------------------------------- */

static int limit(int value, int most)
{
    return most < 0 || value < 0 ? 0 : value > most ? most : value;
}

/* One row of the picture, each pixel `zoom` times, from the visible part on. Three pixels of the screen go into one tryte. */
static void enlarge(const char *row, char *to, int count)
{
    int at = left / zoom;              /* pixel of the picture */
    int again = zoom - left % zoom;    /* so often it still comes */
    int three = row[at / 3];
    int place = at % 3;
    int color;
    for (int i = 0; i < place; i++) {
        three = three >> 3;
    }
    color = three - 27 * (three >> 3);
    for (int i = 0; i < count; i += 3) {
        int out[3];
        for (int j = 0; j < 3; j++) {
            out[j] = color;
            if (--again == 0) {
                again = zoom;
                at++;
                if (++place == 3) {
                    place = 0;
                    three = row[at / 3];
                } else {
                    three = three >> 3;
                }
                color = three - 27 * (three >> 3);
            }
        }
        *to++ = out[0] + 27 * out[1] + 729 * out[2];
    }
}

static void draw(void)
{
    static char line[WIDTH / 3 + 1];
    int wide = width * zoom;
    int high = height * zoom;
    int stride = (width + 2) / 3;
    int x = wide < WIDTH ? (WIDTH - wide) / 2 / 3 * 3 : 0;
    int y = high < HEIGHT ? (HEIGHT - high) / 2 : 0;
    int count = wide < WIDTH ? wide : WIDTH;
    int made = -1;
    if (file == NULL) {
        gui_clear(window, PICTURE, GREY);
        return;
    }
    left = limit(left, wide - WIDTH);
    top = limit(top, high - HEIGHT);
    if (wide < WIDTH || high < HEIGHT) {
        gui_clear(window, PICTURE, GREY);
    }
    for (int i = 0; i < HEIGHT && i < high; i++) {
        int from = (top + i) / zoom;
        char *row = file + HEADER + from * stride;
        if (zoom == 1 && left % 3 == 0) {
            gui_dots(window, PICTURE, x, y + i, count, row + left / 3);
            continue;
        }
        if (from != made) {
            enlarge(row, line, count);
            made = from;
        }
        gui_dots(window, PICTURE, x, y + i, count, line);
    }
}

static void show(void)
{
    char say[160];
    if (file == NULL) {
        gui_title(window, NAME);
        gui_text(window, SAY, "File, Open shows a picture. PgUp and PgDn go through its folder.");
    } else {
        snprintf(say, sizeof(say), "%s - %s", NAME, path_name(path));
        gui_title(window, say);
        sprintf(say, "%d x %d pixels", width, height);
        strcat(say, origin);
        if (zoom > 1) {
            sprintf(say + strlen(say), ", %d times as large", zoom);
        }
        strcat(say, slides ? ", slide show" : "");
        gui_text(window, SAY, say);
    }
    draw();
}

/* --- reading ------------------------------------------------------------------------------------------------------------------------- */

static void forget(void)
{
    while (undos > 0) {
        image_free(&before[--undos]);
    }
}

static int say_no(const char *why)
{
    slides = 0;
    gui_message(NAME, why, "&OK");
    return 0;
}

/* Makes `file` of the picture. 0: no memory, and what was there stays */
static int render(void)
{
    static struct image_colors colors;
    int size = HEADER + (picture.width + 2) / 3 * picture.height;
    char *data = malloc(size);
    image_paint(&colors);
    if (data == NULL || image_dots(&picture, &colors, how, data + HEADER) != 1) {
        free(data);
        return 0;
    }
    memcpy(data, "PIC\u{1}", 4);
    data[4] = width = picture.width;
    data[5] = height = picture.height;
    free(file);
    file = data;
    length = size;
    return 1;
}

static void busy(const char *what)
{
    gui_text(window, SAY, what);
}

static void open_file(const char *from)
{
    struct image new;
    struct image old = picture;
    char why[60];
    int full_width;
    int full_height;
    int result;
    busy("Reading the picture ...");
    result = image_load(&new, from, image_most(), IMAGE_WHITE);
    if (result == 1) {
        int wide = new.width;
        int high = new.height;
        full_width = new.full_width;
        full_height = new.full_height;
        if (stricmp(path_extension(from), ".PIC") != 0) {      /* a .PIC is mixed already, and mixtures cannot be made smaller */
            image_fit(&wide, &high, WIDTH, FIT_H);
        }
        result = image_resize(&new, wide, high);
    }
    if (result == 1) {
        picture = new;
        if (!render()) {
            picture = old;
            result = E_NOMEM;
        }
    }
    if (result == 1) {
        image_free(&old);
        forget();
        zoom = 1;
        left = 0;
        top = 0;
        origin[0] = 0;
        if (width != full_width || height != full_height) {
            sprintf(origin, ", made of %d x %d", full_width, full_height);
        }
        strcat(origin, picture.part ? ", the end is missing" : "");
        strlcpy(path, from, sizeof(path));
    } else {
        image_free(&new);
        strlcpy(why, image_error(result), sizeof(why));
        why[0] -= why[0] >= 'a' && why[0] <= 'z' ? 'a' - 'A' : 0;
        strcat(why, ".");
        say_no(why);
    }
    show();
}

/* --- changing ------------------------------------------------------------------------------------------------------------------------ */

/* Keeps the picture for "Undo". When there is no more memory, the oldest ones go. */
static int remember(void)
{
    if (undos == UNDOS) {
        image_free(&before[0]);
        undos--;
        memmove(before, before + 1, undos * sizeof(struct image));
    }
    while (image_copy(&before[undos], &picture) != 1) {
        if (undos == 0) {
            return 0;
        }
        image_free(&before[0]);
        undos--;
        memmove(before, before + 1, undos * sizeof(struct image));
    }
    undos++;
    return 1;
}

static void undo(void)
{
    if (undos == 0) {
        return;
    }
    image_free(&picture);
    picture = before[--undos];
    render();
    show();
}

/* Two numbers in a line of text, such as "320 x 200" */
static int two_numbers(const char *text, int *a, int *b)
{
    char *end;
    *a = strtol(text, &end, 10);
    while (*end == ' ' || *end == 'x' || *end == 'X' || *end == ',') {
        end++;
    }
    *b = strtol(end, NULL, 10);
    return *a >= 1 && *b >= 1 && *a <= 2000 && *b <= 2000;
}

static int change_size(void)
{
    char text[20];
    int wide;
    int high;
    sprintf(text, "%d x %d", picture.width, picture.height);
    if (!gui_ask("Size", "Width and height, 1 to 2000", text, sizeof(text))) {
        return 0;
    }
    if (!two_numbers(text, &wide, &high)) {
        say_no("Type two numbers from 1 to 2000, such as 320 x 200.");
        return 0;
    }
    return image_resize(&picture, wide, high);
}

static int fewer_colors(void)
{
    static struct image_colors colors;
    char text[6] = "9";
    int count;
    int result;
    if (!gui_ask("Fewer colours", "How many, 1 to 27? The best ones are chosen", text, sizeof(text))) {
        return 0;
    }
    count = atoi(text);
    if (count < 1 || count > 27) {
        say_no("Type a number from 1 to 27.");
        return 0;
    }
    result = image_choose(&colors, &picture, count);
    return result == 1 ? image_reduce(&picture, &colors, how) : result;
}

static int cut_visible(void)
{
    int wide = WIDTH / zoom;
    int high = HEIGHT / zoom;
    if (width <= wide && height <= high) {
        say_no("All of the picture is visible. Make it larger with + and pull the part that you want into the window.");
        return 0;
    }
    return image_crop(&picture, left / zoom, top / zoom, wide, high);
}

/* 1 done, 0 nothing, or an error */
static int do_change(int line)
{
    switch (line) {
    case M_BRIGHTER: image_light(&picture, 2, 100); return 1;
    case M_DARKER:   image_light(&picture, -2, 100); return 1;
    case M_MORE:     image_light(&picture, 0, 125); return 1;
    case M_LESS:     image_light(&picture, 0, 80); return 1;
    case M_INVERT:   image_invert(&picture); return 1;
    case M_GREY:     image_grey(&picture); return 1;
    case M_BLUR:     return image_blur(&picture);
    case M_SHARPEN:  return image_sharpen(&picture);
    case M_EDGES:    return image_edges(&picture);
    case M_RIGHT:    return image_turn(&picture, IMAGE_RIGHT);
    case M_LEFT:     return image_turn(&picture, IMAGE_LEFT);
    case M_MIRROR:   return image_turn(&picture, IMAGE_MIRROR);
    case M_FLIP:     return image_turn(&picture, IMAGE_FLIP);
    case M_SIZE:     return change_size();
    case M_CUT:      return cut_visible();
    case M_COLORS:   return fewer_colors();
    }
    return 0;
}

static void change(int line)
{
    int result;
    slides = 0;
    if (file == NULL) {
        return;
    }
    if (!remember()) {
        say_no("There is not enough memory.");
        return;
    }
    busy("Working ...");
    result = do_change(line);
    if (result == 1 && !render()) {
        result = E_NOMEM;
    }
    if (result != 1) {                 /* as it was */
        image_free(&picture);
        picture = before[--undos];
        if (result < 0) {
            say_no("There is not enough memory.");
        }
    } else if (line == M_CUT) {
        zoom = 1;
        left = 0;
        top = 0;
    }
    show();
}

/* The next picture of the folder by name; after the last one comes the first. way: 1 or -1 */
static void go_on(int way)
{
    struct find f;
    char pattern[PATH_MAX];
    char near[PATH_MAX] = "";          /* the nearest one in this direction */
    char far[PATH_MAX] = "";           /* and the one to begin with again */
    const char *here = path_name(path);
    if (here - path + strlen("*.*") >= PATH_MAX) {
        return;                        /* no room to ask for the other files of this folder */
    }
    strcpy(pattern, path);
    strcpy(path_name(pattern), "*.*");
    for (int ok = find_first(&f, pattern); ok > 0; ok = find_next(&f)) {
        const char *kind = path_extension(f.name);
        if (stricmp(kind, ".PIC") != 0 && stricmp(kind, ".BMP") != 0 && stricmp(kind, ".PNG") != 0 && stricmp(kind, ".GIF") != 0) {
            continue;
        }
        if (way * stricmp(f.name, here) > 0 && (near[0] == 0 || way * stricmp(f.name, path_name(near)) < 0)) {
            strcpy(near, f.path);
        }
        if (far[0] == 0 || way * stricmp(f.name, path_name(far)) < 0) {
            strcpy(far, f.path);
        }
    }
    if (near[0] || far[0]) {
        open_file(near[0] ? near : far);
    }
}

/* --- what the user does ------------------------------------------------------------------------------------------------------------------ */

static void set_zoom(int to)
{
    if (file == NULL || to < 1 || to > 9) {
        return;
    }
    left = (left + WIDTH / 2) * to / zoom - WIDTH / 2;         /* the middle stays in the middle */
    top = (top + HEIGHT / 2) * to / zoom - HEIGHT / 2;
    zoom = to;
    show();
}

static void move(int x, int y)
{
    int old_left = left;
    int old_top = top;
    left = limit((left + x) / 3 * 3, width * zoom - WIDTH);
    top = limit(top + y, height * zoom - HEIGHT);
    if (left != old_left || top != old_top) {
        draw();
    }
}

/* The .PIC is what the window shows; the .BMP has all colours that the machine knows. */
static void save(const char *kind)
{
    char other[PATH_MAX];
    int result;
    strcpy(other, path);
    if (path_extension(other) - other + strlen(kind) >= PATH_MAX) {
        say_no(kind[1] == 'P' ? "There is no room for .PIC behind this path." : "There is no room for .BMP behind this path.");
        return;
    }
    strcpy(path_extension(other), kind);
    if (gui_file("Save the picture", other, kind[1] == 'P' ? "*.PIC" : "*.BMP", 1) != 1) {
        return;
    }
    if (kind[1] == 'P') {
        if (!gui_save(NAME, other, file, length)) {
            return;
        }
    } else {
        if (stricmp(path_extension(other), ".PIC") == 0) {
            say_no("A .BMP needs another ending than .PIC.");
            return;
        }
        result = image_save(&picture, other);
        if (result != 1) {
            gui_message(NAME, image_error(result), "&OK");
            return;
        }
    }
    strcpy(path, other);
    show();
}

static void take_menu(int line)
{
    char other[PATH_MAX];
    strcpy(other, path);
    switch (line) {
    case M_OPEN:
        slides = 0;
        if (gui_file("Open a picture", other, PATTERNS, 0) == 1) {
            open_file(other);
        }
        break;
    case M_SAVE:
    case M_SAVE_BMP:
        if (file) {
            save(line == M_SAVE ? ".PIC" : ".BMP");
        }
        break;
    case M_UNDO:    undo(); break;
    case M_SPREAD:
        how = how == IMAGE_PATTERN ? IMAGE_SPREAD : IMAGE_PATTERN;
        if (file) {
            render();
            show();
        }
        break;
    case M_NEXT:
    case M_BEFORE:
        go_on(line == M_NEXT ? 1 : -1);
        break;
    case M_SLIDES:
        slides = !slides && file;
        show();
        break;
    case M_LARGER:  set_zoom(zoom + 1); break;
    case M_SMALLER: set_zoom(zoom - 1); break;
    case M_HELP:    gui_help("VIEW"); break;
    default:        change(line); break;
    }
}

static void take_key(int key)
{
    switch (KEY_CODE(key)) {
    case KEY_LEFT:  move(-72, 0); break;
    case KEY_RIGHT: move(72, 0); break;
    case KEY_UP:    move(0, -72); break;
    case KEY_DOWN:  move(0, 72); break;
    default:
        if (KEY_CHAR(key) == '+' || KEY_CHAR(key) == '-') {
            set_zoom(zoom + (KEY_CHAR(key) == '+' ? 1 : -1));
        }
    }
}

static void take_mouse(struct gui_event *e)
{
    static int held;
    static int from_x;
    static int from_y;
    if (e->text[1]) {
        move(0, e->text[1] * 24);
    }
    if (e->text[0] && !held) {
        from_x = e->a;
        from_y = e->b;
    } else if (!e->text[0] && held) {
        move(from_x - e->a, from_y - e->b);                    /* the picture was pulled to here */
    }
    held = e->text[0] != 0;
}

int main(int argc, char **argv)
{
    struct gui_event e;
    if (help_wanted(argc, argv, "VIEW")) {
        return 0;
    }
    if (gui_start() < 0) {
        return 1;
    }
    window = gui_window(NAME, COLS, ROWS);
    gui_menu(window, menu);
    gui_control(window, PICTURE, GUI_CANVAS, 2, 0, WIDTH / GUI_CELL_WIDTH, HEIGHT / GUI_CELL_HEIGHT, "");
    gui_control(window, SAY, GUI_LABEL, 2, 21, COLS - 4, 1, "");
    if (argc > 1) {
        char full[PATH_MAX];
        path_full(full, argv[1]);
        open_file(full);
    } else {
        strcpy(path, "C:\\");
        show();
    }
    for (;;) {
        int result = gui_wait(&e, slides ? SLIDE : -1);
        if (result < 0 || result > 0 && (e.kind == GUI_CLOSE || e.kind == GUI_MENU && e.a == M_LEAVE)) {
            break;
        }
        if (result == 0) {
            go_on(1);
        } else if (e.kind == GUI_MENU) {
            take_menu(e.a);
        } else if (e.kind == GUI_KEY) {
            take_key(e.a);
        } else if (e.kind == GUI_MOUSE) {
            take_mouse(&e);
        }
    }
    gui_end();
    return 0;
}
