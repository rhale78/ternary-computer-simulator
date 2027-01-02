/* music.c - a music box: three voices, a grid of notes, and the three voices of the sound chip to play them. The file is a
   text: the speed, then for each voice its kind of tone and its notes, one word for each step. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <gui.h>

#define NAME      "Music"
#define VOICES    3
#define PAGE      32                   /* steps that are visible */
#define PAGES     8
#define STEPS     (PAGE * PAGES)
#define NOTES     26                   /* C3 to C#5 */
#define NONE      -1

#define STEP_W    12                   /* pixels: a note is as high as a dot of a text screen, 7 */
#define NOTE_H    7
#define KEYS_W    24                   /* the names on the left */
#define TOP       7                    /* the row with the mark that runs */
#define GRID_COLS 68
#define GRID_ROWS 14
#define COLS      76
#define ROWS      21

enum { GRID = 1, PLAY, BACK, ON, WHERE, SLOWER, FASTER, SPEED, SOFT, BRIGHT, NOISE, VOICE = 20 };
enum { M_NEW = 1, M_OPEN, M_SAVE, M_SAVE_AS, M_LEAVE = 6, M_PLAY = 8, M_START, M_COPY, M_EMPTY, M_ADD = 13, M_REMOVE,
       M_HELP = 16 };

static const char menu[] =
    "&File\n &New\n &Open\u{2026}\tCtrl+O\n &Save\tCtrl+S\n Save &as\u{2026}\n -\n L&eave\n"
    "&Music\n &Play or stop\tF5\n Play from the &beginning\tF6\n &Copy the page before\n &Empty this page\n -\n &Add a page\n"
    " &Remove the last page\n&Help\n &Help\tF1\n";

/* Hertz of the notes from C3 on */
static const int hertz[NOTES] = { 131, 139, 147, 156, 165, 175, 185, 196, 208, 220, 233, 247, 262, 277, 294, 311, 330, 349,
                                  370, 392, 415, 440, 466, 494, 523, 554 };
static const char *names[] = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
static const int colors[VOICES] = { RED, BLUE, DARKGREEN };

static char notes[VOICES][STEPS];
static char tones[VOICES] = { 0, 0, 0 };                       /* -1 square, 0 triangle, 1 noise */
static int pages = 1;
static int page;
static int voice;
static int speed = 120;                /* quarters in a minute; a quarter is four steps */
static int row = NOTES - 13;           /* the mark for the keys: a note ... */
static int column;                     /* ... and a step on this page */
static int playing;
static int step;                       /* that sounds now */
static int next_at;                    /* when the next one begins */
static int changed;
static char path[PATH_MAX];
static int window;

/* --- sound ----------------------------------------------------------------------------------------------------------------------- */

/* When this program is killed, the kernel silences the voices. */
static void sound(int number, int frequency)
{
    int soft = tones[number] == 0;
    dos_voice(number - 1, frequency, tones[number], soft ? 11 : 5);        /* a triangle is quieter than the others */
    if (frequency) {
        /* Like a string that was struck: quickly softer at first, then slowly. The step that comes first stands on the right. */
        dos_envelope(number - 1, soft ? 0t0T0000T000T00T0T : 0t0000000T000000T0, 0);
    }
}

static int fresh = 1;                  /* nothing sounds yet */

static void silence(void)
{
    for (int i = 0; i < VOICES; i++) {
        sound(i, 0);
    }
    fresh = 1;
}

static void sound_step(void)
{
    static int sounds[VOICES];         /* what is heard now; a note over several steps is struck only once */
    for (int i = 0; i < VOICES; i++) {
        int frequency = notes[i][step] == NONE ? 0 : hertz[notes[i][step]];
        if (fresh || frequency != sounds[i]) {
            sound(i, frequency);
        }
        sounds[i] = frequency;
    }
    fresh = 0;
}

/* --- the picture ------------------------------------------------------------------------------------------------------------------ */

static int is_black(int note)
{
    return names[note % 12][1] == '#';
}

/* Rows of black keys have a dotted line: GREY, WHITE, WHITE, three pixels in a tryte. */
#define DOTS_3 (GREY + 27 * WHITE + 729 * WHITE)
static char dotted[PAGE * STEP_W / 3];

static int y_of(int note)
{
    return TOP + (NOTES - 1 - note) * NOTE_H;
}

static void draw_cell(int note, int at)
{
    int x = KEYS_W + at * STEP_W;
    int y = y_of(note);
    gui_fill(window, GRID, x, y, STEP_W, NOTE_H, WHITE);
    if (is_black(note)) {
        gui_dots(window, GRID, x, y + 3, STEP_W, dotted);
    }
    gui_fill(window, GRID, x, y, 1, NOTE_H, at % 4 == 0 ? GREY : CREAM);
    for (int i = 0; i < VOICES; i++) {                         /* the voice that is worked on lies above the others */
        int v = (voice + 1 + i) % VOICES;
        if (notes[v][page * PAGE + at] == note) {
            gui_fill(window, GRID, x + 1, y, STEP_W - 1, NOTE_H, colors[v]);
        }
    }
    if (note == row && at == column) {
        gui_fill(window, GRID, x + 4, y + 2, 5, 3, BLACK);
    }
}

static void draw_mark(int at, int color)
{
    gui_fill(window, GRID, KEYS_W + at * STEP_W, 0, STEP_W, TOP, color);
}

static void draw_grid(void)
{
    char say[8];
    gui_clear(window, GRID, WHITE);
    for (int note = 0; note < NOTES; note++) {
        int y = y_of(note);
        if (is_black(note)) {
            gui_dots(window, GRID, KEYS_W, y + 3, PAGE * STEP_W, dotted);
            gui_fill(window, GRID, 0, y, 12, NOTE_H, BLACK);
        }
        if (note % 12 == 0) {
            sprintf(say, "C%d", 3 + note / 12);
            gui_draw(window, GRID, 12, y - 2, say, BLACK);
            gui_line(window, GRID, 0, y + NOTE_H - 1, KEYS_W + PAGE * STEP_W, y + NOTE_H - 1, GREY);
        }
    }
    for (int at = 0; at <= PAGE; at++) {
        gui_fill(window, GRID, KEYS_W + at * STEP_W, TOP, 1, NOTES * NOTE_H, at % 4 == 0 ? GREY : CREAM);
    }
    for (int i = 0; i < VOICES; i++) {
        for (int at = 0; at < PAGE; at++) {
            int note = notes[(voice + 1 + i) % VOICES][page * PAGE + at];
            if (note != NONE) {
                draw_cell(note, at);
            }
        }
    }
    draw_cell(row, column);
    if (playing && step / PAGE == page) {
        draw_mark(step % PAGE, ORANGE);
    }
}

static void show_texts(void)
{
    char say[60];
    snprintf(say, sizeof(say), "%s - %s%s", NAME, path[0] ? path_name(path) : "new", changed ? " *" : "");
    gui_title(window, say);
    sprintf(say, "Page %d of %d", page + 1, pages);
    gui_text(window, WHERE, say);
    sprintf(say, "Speed %d", speed);
    gui_text(window, SPEED, say);
    gui_text(window, PLAY, playing ? "&Stop" : "&Play");
    gui_value(window, VOICE + voice, 1);
    gui_value(window, tones[voice] < 0 ? BRIGHT : tones[voice] > 0 ? NOISE : SOFT, 1);
    gui_enable(window, BACK, page > 0);
    gui_enable(window, ON, page < pages - 1);
}

static void show_all(void)
{
    show_texts();
    draw_grid();
}

static void has_changed(void)
{
    if (!changed) {
        changed = 1;
        show_texts();
    }
}

static void go_page(int to)
{
    if (to >= 0 && to < pages && to != page) {
        page = to;
        show_all();
    }
}

static void build(void)
{
    char say[12];
    memset(dotted, DOTS_3, sizeof(dotted));
    window = gui_window(NAME, COLS, ROWS);
    gui_menu(window, menu);
    gui_control(window, GRID, GUI_CANVAS, 4, 2, GRID_COLS, GRID_ROWS, "");
    for (int i = 0; i < VOICES; i++) {
        sprintf(say, "Voice &%d", i + 1);
        gui_control(window, VOICE + i, GUI_CHOICE, 4 + 14 * i, 0, 11, 1, say);
        gui_control(window, VOICE + VOICES + i, GUI_CANVAS, 15 + 14 * i, 0, 2, 1, "");
        gui_clear(window, VOICE + VOICES + i, colors[i]);
    }
    gui_control(window, SOFT, GUI_CHOICE, 46, 0, 8, 1, "so&ft");
    gui_control(window, BRIGHT, GUI_CHOICE, 55, 0, 10, 1, "&bright");
    gui_control(window, NOISE, GUI_CHOICE, 66, 0, 9, 1, "&noise");
    gui_control(window, PLAY, GUI_BUTTON, 4, 17, 10, 1, "&Play");
    gui_control(window, BACK, GUI_BUTTON, 17, 17, 5, 1, "<");
    gui_control(window, WHERE, GUI_LABEL, 24, 17, 13, 1, "");
    gui_control(window, ON, GUI_BUTTON, 38, 17, 5, 1, ">");
    gui_control(window, SLOWER, GUI_BUTTON, 48, 17, 5, 1, "&-");
    gui_control(window, SPEED, GUI_LABEL, 55, 17, 11, 1, "");
    gui_control(window, FASTER, GUI_BUTTON, 67, 17, 5, 1, "&+");
    gui_control(window, VOICE + 9, GUI_LABEL, 4, 19, COLS - 5, 1,
                "Click sets a note or takes it away. Equal notes in a row sound as one.");
}

/* --- notes ---------------------------------------------------------------------------------------------------------------------------- */

static void set_note(int at, int note)
{
    int place = page * PAGE + at;
    int before = notes[voice][place];
    if (before == note) {
        return;
    }
    notes[voice][place] = note;
    if (before != NONE) {
        draw_cell(before, at);
    }
    if (note != NONE) {
        draw_cell(note, at);
        if (!playing) {                /* let it be heard */
            sound(voice, hertz[note]);
            next_at = dos_millis() + 150;
        }
    }
    has_changed();
}

static void put_mark(int note, int at)
{
    int old_row = row;
    int old_column = column;
    row = note < 0 ? 0 : note >= NOTES ? NOTES - 1 : note;
    column = at;
    if (column < 0 || column >= PAGE) {
        int to = page + (column < 0 ? -1 : 1);
        column = to < 0 ? 0 : to >= pages ? PAGE - 1 : column < 0 ? PAGE - 1 : 0;
        if (to >= 0 && to < pages) {
            go_page(to);
            return;
        }
    }
    draw_cell(old_row, old_column);
    draw_cell(row, column);
}

static void clear(void)
{
    memset(notes, NONE, sizeof(notes));
    memset(tones, 0, sizeof(tones));
    pages = 1;
    page = 0;
    step = 0;
    speed = 120;
}

/* --- files -------------------------------------------------------------------------------------------------------------------------------- */

/* "C#4" -> 13, "." -> NONE, anything else -> NOTES */
static int read_note(const char *word)
{
    int note = 0;
    int length = word[1] == '#' ? 2 : 1;
    if (strcmp(word, ".") == 0) {
        return NONE;
    }
    while (note < 12 && (strncmp(names[note], word, length) != 0 || names[note][length] != 0)) {
        note++;
    }
    if (note == 12 || word[length] < '3' || word[length] > '5' || word[length + 1]) {
        return NOTES;
    }
    note += 12 * (word[length] - '3');
    return note < NOTES ? note : NOTES;
}

/* Everything is read beside the music that is here, so that a wrong file changes nothing. */
static int parse(char *text)
{
    static char read[VOICES][STEPS];
    char read_tones[VOICES];
    int read_speed = 0;
    int longest = 0;
    char *word = strtok(text, " \r\n");
    if (word == NULL || strcmp(word, "MUSIC") != 0 || (word = strtok(NULL, " \r\n")) == NULL) {
        return 0;
    }
    read_speed = atoi(word);
    if (read_speed < 40 || read_speed > 240) {
        return 0;
    }
    memset(read, NONE, sizeof(read));
    word = strtok(NULL, " \r\n");
    for (int i = 0; i < VOICES; i++) {
        int count = 0;
        if (word == NULL || strcmp(word, "voice") != 0 || (word = strtok(NULL, " \r\n")) == NULL) {
            return 0;
        }
        read_tones[i] = strcmp(word, "bright") == 0 ? -1 : strcmp(word, "noise") == 0 ? 1 : 0;
        if (read_tones[i] == 0 && strcmp(word, "soft") != 0) {
            return 0;
        }
        while ((word = strtok(NULL, " \r\n")) != NULL && strcmp(word, "voice") != 0) {
            int note = read_note(word);
            if (note == NOTES || count == STEPS) {
                return 0;
            }
            read[i][count++] = note;
        }
        longest = count > longest ? count : longest;
    }
    if (word != NULL) {
        return 0;                      /* a fourth voice */
    }
    clear();
    memcpy(notes, read, sizeof(notes));
    memcpy(tones, read_tones, sizeof(tones));
    speed = read_speed;
    pages = longest <= PAGE ? 1 : (longest + PAGE - 1) / PAGE;
    return 1;
}

static void stop(void)
{
    playing = 0;
    next_at = 0;
    silence();
}

static void open_file(const char *from)
{
    char *text = gui_load(NAME, from, 9000, NULL);
    if (text == NULL) {
        return;
    }
    if (parse(text)) {
        stop();
        strlcpy(path, from, sizeof(path));
        changed = 0;
    } else {
        gui_message(NAME, "This is not a piece of MUSIC.", "&OK");
    }
    free(text);
    show_all();
}

static int save_as(void);

static int save(void)
{
    static const char *tone_names[] = { "bright", "soft", "noise" };
    char *text;
    char *to;
    int result;
    if (path[0] == 0) {
        return save_as();
    }
    text = malloc(VOICES * (STEPS * 4 + 20) + 20);
    if (text == NULL) {
        gui_message(NAME, "There is not enough memory to save.", "&OK");
        return 0;
    }
    to = text + sprintf(text, "MUSIC %d\n", speed);
    for (int i = 0; i < VOICES; i++) {
        to += sprintf(to, "voice %s\n", tone_names[tones[i] + 1]);
        for (int at = 0; at < pages * PAGE; at++) {
            int note = notes[i][at];
            to += note == NONE ? sprintf(to, ".") : sprintf(to, "%s%d", names[note % 12], 3 + note / 12);
            *to++ = at % 16 == 15 ? '\n' : ' ';
        }
    }
    result = gui_save(NAME, path, text, to - text);
    free(text);
    if (result) {
        changed = 0;
        show_texts();
    }
    return result;
}

static int save_as(void)
{
    char other[PATH_MAX];
    char old[PATH_MAX];
    strcpy(other, path);
    strcpy(old, path);
    if (gui_file("Save the music", other, "*.MUS", 1) != 1) {
        return 0;
    }
    strcpy(path, other);
    if (!save()) {
        strcpy(path, old);
        return 0;
    }
    return 1;
}

static int may_go(void)
{
    int answer;
    if (!changed) {
        return 1;
    }
    answer = gui_message(NAME, "The music was changed. Save it?", "&Save|&Don't save|&Cancel");
    return answer == 0 ? save() : answer == 1;
}

/* --- playing ---------------------------------------------------------------------------------------------------------------------------------- */

static void play(int from)
{
    step = from;
    playing = 1;
    page = step / PAGE;
    show_all();
    next_at = dos_millis();
    step--;                            /* the first beat goes on to it */
}

/* The next step is due. Its time counts from the one before, so a slow moment does not change the speed. */
static void beat(void)
{
    if (!playing) {
        silence();                     /* the end of a note that was only tried */
        next_at = 0;
        return;
    }
    if (step >= 0 && step / PAGE == page) {
        draw_mark(step % PAGE, WHITE);
    }
    step = (step + 1) % (pages * PAGE);
    sound_step();
    next_at += 15000 / speed;
    if (next_at - dos_millis() < 0) {
        next_at = dos_millis() + 1;    /* the program had to wait, for example for a question */
    }
    if (step / PAGE != page) {
        go_page(step / PAGE);
    } else {
        draw_mark(step % PAGE, ORANGE);
    }
}

static void start_or_stop(int from)
{
    if (playing) {
        stop();
        show_all();
    } else {
        play(from);
    }
}

/* --- what the user does ----------------------------------------------------------------------------------------------------------------------------- */

static void take_menu(int line)
{
    char other[PATH_MAX];
    if (playing && line != M_PLAY && line != M_HELP && line >= M_NEW && line <= M_REMOVE) {
        stop();
        show_all();
    }
    switch (line) {
    case M_NEW:
        if (may_go()) {
            clear();
            path[0] = 0;
            changed = 0;
            show_all();
        }
        break;
    case M_OPEN:
        strcpy(other, path[0] ? path : "C:\\SAMPLES\\");
        if (may_go() && gui_file("Open music", other, "*.MUS", 0) == 1) {
            open_file(other);
        }
        break;
    case M_SAVE:    save(); break;
    case M_SAVE_AS: save_as(); break;
    case M_PLAY:    start_or_stop(page * PAGE); break;
    case M_START:   play(0); break;
    case M_COPY:
        if (page > 0) {
            for (int i = 0; i < VOICES; i++) {
                memcpy(&notes[i][page * PAGE], &notes[i][(page - 1) * PAGE], PAGE);
            }
            changed = 1;
            show_all();
        }
        break;
    case M_EMPTY:
        for (int i = 0; i < VOICES; i++) {
            memset(&notes[i][page * PAGE], NONE, PAGE);
        }
        changed = 1;
        show_all();
        break;
    case M_ADD:
        if (pages < PAGES) {
            page = pages++;
            changed = 1;
            show_all();
        } else {
            gui_message(NAME, "A piece has at most eight pages.", "&OK");
        }
        break;
    case M_REMOVE:
        if (pages > 1) {
            pages--;
            for (int i = 0; i < VOICES; i++) {
                memset(&notes[i][pages * PAGE], NONE, PAGE);
            }
            page = page < pages ? page : pages - 1;
            changed = 1;
            show_all();
        }
        break;
    case M_HELP:    gui_help("MUSIC"); break;
    }
}

static void take_click(int id)
{
    switch (id) {
    case PLAY: start_or_stop(page * PAGE); break;
    case BACK: go_page(page - 1); break;
    case ON:   go_page(page + 1); break;
    case SLOWER:
    case FASTER:
        speed += id == FASTER ? 10 : -10;
        speed = speed < 40 ? 40 : speed > 240 ? 240 : speed;
        changed = 1;
        show_texts();
        break;
    }
}

static void take_mouse(struct gui_event *e)
{
    static int drawing;                /* 1 the button sets notes, 2 it takes them away, 0 it is up */
    int at = (e->a - KEYS_W) / STEP_W;
    int note = NOTES - 1 - (e->b - TOP) / NOTE_H;
    if (e->text[0] == 0) {
        drawing = 0;
        return;
    }
    if (e->a < KEYS_W || at >= PAGE || e->b < TOP || note < 0) {
        return;
    }
    if (drawing == 0) {
        drawing = __trit(e->text[0], 0) == 1 && notes[voice][page * PAGE + at] != note ? 1 : 2;
    }
    if (note != row || at != column) {
        put_mark(note, at);
    }
    if (drawing == 1) {
        set_note(at, note);
    } else if (notes[voice][page * PAGE + at] == note) {
        set_note(at, NONE);
    }
}

static void take_key(int key, int id)
{
    if (id != GRID) {
        return;
    }
    switch (KEY_CODE(key)) {
    case KEY_LEFT:  put_mark(row, column - 1); break;
    case KEY_RIGHT: put_mark(row, column + 1); break;
    case KEY_UP:    put_mark(row + 1, column); break;
    case KEY_DOWN:  put_mark(row - 1, column); break;
    case KEY_PGUP:  go_page(page - 1); break;
    case KEY_PGDN:  go_page(page + 1); break;
    case KEY_SPACE:
    case KEY_ENTER:
        set_note(column, notes[voice][page * PAGE + column] == row ? NONE : row);
        break;
    }
}

static int wait_event(struct gui_event *e)
{
    int left;
    if (next_at == 0) {
        return gui_wait(e, -1);
    }
    left = next_at - dos_millis();
    return left <= 0 ? 0 : gui_wait(e, left);
}

int main(int argc, char **argv)
{
    struct gui_event e;
    if (help_wanted(argc, argv, "MUSIC")) {
        return 0;
    }
    if (gui_start() < 0) {
        return 1;
    }
    atexit(silence);
    build();
    clear();
    if (argc > 1) {
        char full[PATH_MAX];
        path_full(full, argv[1]);
        open_file(full);
    } else {
        show_all();
    }
    for (;;) {
        int result = wait_event(&e);
        if (result < 0) {
            break;
        }
        if (result == 0) {
            beat();
            continue;
        }
        switch (e.kind) {
        case GUI_CLOSE:
        case GUI_MENU:
            if (e.kind == GUI_CLOSE || e.a == M_LEAVE) {
                stop();
                if (may_go()) {
                    gui_end();
                    return 0;
                }
                show_all();
            } else {
                take_menu(e.a);
            }
            break;
        case GUI_CLICK: take_click(e.id); break;
        case GUI_CHANGE:
            if (e.a && e.id >= VOICE) {
                voice = e.id - VOICE;
                show_all();
            } else if (e.a) {
                tones[voice] = e.id == BRIGHT ? -1 : e.id == NOISE ? 1 : 0;
                has_changed();
            }
            break;
        case GUI_KEY:   take_key(e.a, e.id); break;
        case GUI_MOUSE:
            if (e.id == GRID) {
                take_mouse(&e);
            }
            break;
        }
    }
    gui_end();
    return 0;
}
