namespace TernarySim.SystemImage.Tests.Win;

/// <summary>Programs with windows for the tests, written with gui.h.</summary>
internal static class GuestPrograms
{
    /// <summary>One of each control. Its label says what the last event was.</summary>
    public const string Demo = """
        #include <gui.h>
        #include <stdio.h>
        #include <stdlib.h>
        int main(int argc, char **argv)
        {
            struct gui_event e;
            char say[100];
            int where = gui_start();
            int w = gui_window("Demo", 60, 18);
            int percent = 10;
            gui_menu(w, "File\n Count\tCtrl+T\n -\n Leave\n");
            gui_control(w, 1, GUI_LABEL, 1, 0, 50, 1, "nothing yet");
            gui_control(w, 2, GUI_BUTTON, 1, 2, 14, 1, "&Press me");
            gui_control(w, 3, GUI_CHECK, 18, 2, 12, 1, "&Loud");
            gui_control(w, 4, GUI_CHOICE, 1, 4, 10, 1, "&Red");
            gui_control(w, 5, GUI_CHOICE, 12, 4, 10, 1, "&Blue");
            gui_value(w, 4, 1);
            gui_control(w, 6, GUI_FIELD, 1, 6, 24, 1, "abc");
            gui_control(w, 7, GUI_LIST, 1, 8, 26, 4, "one\t1\ntwo\t2\nthree\t3\nfour\t4\nfive\t5\n");
            gui_control(w, 8, GUI_CANVAS, 30, 4, 28, 8, "");
            gui_control(w, 9, GUI_BAR, 1, 14, 26, 1, "");
            gui_value(w, 9, percent);
            gui_clear(w, 8, YELLOW);
            gui_fill(w, 8, 12, 14, 60, 42, RED);
            gui_line(w, 8, 0, 111, 167, 111, BLUE);
            gui_circle(w, 8, 120, 40, -20, BLACK);
            gui_draw(w, 8, 84, 84, "drawn", BLACK);
            if (where == GUI_WIN) {
                gui_text(w, 1, "in WIN");
            }
            while (gui_wait(&e, -1) > 0) {
                switch (e.kind) {
                case GUI_CLICK:  snprintf(say, 100, "click %d", e.id); break;
                case GUI_CHANGE: snprintf(say, 100, "change %d %d %s", e.id, e.a, e.text); break;
                case GUI_TAKEN:  snprintf(say, 100, "taken %d %d", e.id, e.a); break;
                case GUI_KEY:    snprintf(say, 100, "key %d", KEY_CODE(e.a)); break;
                case GUI_MOUSE:  snprintf(say, 100, "mouse %d at %d %d", e.text[0], e.a / 6, e.b / 14); break;
                case GUI_MENU:   snprintf(say, 100, "menu %d", e.a); break;
                case GUI_CLOSE:
                    if (gui_message("Demo", "Really stop?", "&Yes|&No") == 0) {
                        gui_end();
                        return 0;
                    }
                    snprintf(say, 100, "it stays");
                    break;
                }
                if (e.kind == GUI_MENU && e.a == 3) {
                    gui_end();
                    return 0;
                }
                gui_text(w, 1, say);
            }
            return 1;
        }
        """;

    /// <summary>Counts the letters a, b, c ... that arrive in their order. S: it computes for three seconds. Q: it asks something.</summary>
    public const string Busy = """
        #include <dos.h>
        #include <gui.h>
        #include <stdio.h>
        int main(int argc, char **argv)
        {
            struct gui_event e;
            char say[60];
            int right = 0;
            int wrong = 0;
            int w;
            gui_start();
            w = gui_window("Busy", 40, 6);
            gui_control(w, 1, GUI_LABEL, 1, 1, 38, 1, "ready");
            while (gui_wait(&e, -1) > 0 && e.kind != GUI_CLOSE) {
                int c = e.kind == GUI_KEY ? KEY_CHAR(e.a) : 0;
                if (c == 'S') {
                    int until = dos_millis() + 3000;
                    while (until - dos_millis() > 0) ;
                } else if (c == 'Q') {
                    gui_message("Busy", "Go on?", "&Yes|&No");
                } else if (c == 'a' + right % 26) {
                    right++;
                } else {
                    wrong++;
                }
                snprintf(say, 60, "%d right, %d wrong", right, wrong);
                gui_text(w, 1, say);
            }
            gui_end();
            return 0;
        }
        """;

    public const string Loop = """
        #include <gui.h>
        int main(void)
        {
            gui_start();
            int w = gui_window("Stubborn", 30, 5);
            gui_control(w, 1, GUI_BUTTON, 1, 1, 10, 1, "Press");
            struct gui_event e;
            gui_wait(&e, 100);
            for (;;) { }
        }
        """;

    public const string Flood = """
        #include <gui.h>
        int main(void)
        {
            gui_start();
            int w = gui_window("Flood", 60, 12);
            gui_control(w, 1, GUI_CANVAS, 1, 1, 58, 10, "");
            for (int i = 0;; i++) {
                gui_clear(w, 1, i % 13);
                gui_text(w, 77, "nobody");
            }
        }
        """;

    /// <summary>It takes the page like the library does and writes what makes no sense into it.</summary>
    public const string Liar = """
        #include <gui.h>
        #include <guishare.h>
        #include <dos.h>
        int main(void)
        {
            gui_start();
            int w = gui_window("Liar", 30, 5);
            struct gui_event e;
            struct coninfo c;
            gui_wait(&e, 100);
            dos_coninfo(&c);
            struct gui_share *s = (struct gui_share *)(c.page + GUI_SHARE_AT);
            for (int i = 0; i < GUI_REQUESTS; i++) { s->requests[i] = dos_random(); }
            s->sent = WHAT;
            for (;;) { dos_gotoxy(0, 0); dos_sleep(50); }
        }
        """;

    public const string Crash = """
        #include <gui.h>
        int main(void)
        {
            struct gui_event e;
            int zero = 0;
            gui_start();
            int w = gui_window("Crash", 30, 5);
            gui_control(w, 1, GUI_BUTTON, 1, 1, 10, 1, "Fall");
            gui_wait(&e, -1);
            return 5 / zero;
        }
        """;

    public const string Leaves = """
        #include <gui.h>
        int main(void)
        {
            struct gui_event e;
            gui_start();
            int w = gui_window("Leaves", 30, 5);
            gui_control(w, 1, GUI_BUTTON, 1, 1, 10, 1, "Off");
            gui_wait(&e, -1);
            return 0;
        }
        """;

    /// <summary>A clock that ticks, a window that grows, a line of text, a file and the clipboard.</summary>
    public const string Asks = """
        #include <gui.h>
        #include <stdio.h>
        #include <string.h>
        #include <dos.h>
        int main(void)
        {
            struct gui_event e;
            char say[120];
            char name[30] = "Ada";
            char path[PATH_MAX] = "";
            int ticks = 0;
            int result;
            gui_start();
            int w = gui_window("Asks", 40 + GUI_GROWS, 8);
            gui_control(w, 1, GUI_LABEL, 1, 0, 38, 1, "");
            gui_control(w, 2, GUI_LABEL, 1, 1, 38, 1, "ready");
            gui_control(w, 3, GUI_BUTTON, 1, 3, 10, 1, "&Name");
            gui_control(w, 4, GUI_BUTTON, 13, 3, 10, 1, "&Open");
            gui_control(w, 5, GUI_BUTTON, 25, 3, 10, 1, "&Save");
            gui_control(w, 6, GUI_BUTTON, 1, 5, 10, 1, "&Copy");
            gui_control(w, 7, GUI_LABEL, 13, 5, 20, 2, "first line\nsecond line");
            for (;;) {
                result = gui_wait(&e, 200);
                if (result < 0) {
                    return 1;
                }
                if (result == 0) {
                    if (ticks < 9) {
                        sprintf(say, "tick %d", ++ticks);
                        gui_text(w, 1, say);
                    }
                    continue;
                }
                if (e.kind == GUI_CLOSE) {
                    gui_end();
                    return 0;
                }
                if (e.kind == GUI_SIZE) {
                    sprintf(say, "size %d %d", e.a, e.b);
                    gui_text(w, 2, say);
                }
                if (e.kind != GUI_CLICK) {
                    continue;
                }
                if (e.id == 3) {
                    result = gui_ask("A name", "Who are you?", name, sizeof(name));
                    sprintf(say, "asked %d %s", result, name);
                } else if (e.id == 6) {
                    sprintf(say, "copied %d", gui_copy("from a guest"));
                } else {
                    result = gui_file(e.id == 4 ? "Open a text" : "Save a text", path, "*.TXT", e.id == 5);
                    sprintf(say, "file %d %s", result, path);
                }
                gui_text(w, 2, say);
            }
        }
        """;

    /// <summary>It wants more memory than a guest may have.</summary>
    public const string Greedy = """
        #include <gui.h>
        int main(void)
        {
            struct gui_event e;
            gui_start();
            int w = gui_window("Greedy", 60, 12);
            for (int i = 0; i < 20; i++) {
                gui_control(w, i, GUI_CANVAS, 0, 0, 100, 30, "");
            }
            gui_wait(&e, -1);
            return 0;
        }
        """;

    /// <summary>Its windows come and go without end.</summary>
    public const string Blink = """
        #include <gui.h>
        int main(void)
        {
            struct gui_event e;
            gui_start();
            for (;;) {
                int w = gui_window("Blink", 30, 5);
                gui_menu(w, "Menu\n Entry\n");
                gui_control(w, 1, GUI_FIELD, 1, 1, 10, 1, "text");
                gui_wait(&e, 20);
                gui_close(w);
            }
        }
        """;

    /// <summary>A picture row by row, a file read and saved, and the page of help.</summary>
    public const string Helpers = """
        #include <gui.h>
        #include <csv.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        int main(void)
        {
            struct gui_event e;
            char row[20];
            char word[20];
            char say[60];
            char *text;
            const char *at;
            int w;
            int length;
            gui_start();
            w = gui_window("Helpers", 40, 8);
            gui_control(w, 1, GUI_LABEL, 1, 0, 38, 1, "ready");
            gui_control(w, 2, GUI_BUTTON, 1, 2, 8, 1, "&Load");
            gui_control(w, 3, GUI_BUTTON, 11, 2, 8, 1, "&Save");
            gui_control(w, 4, GUI_BUTTON, 21, 2, 8, 1, "&Help");
            gui_control(w, 6, GUI_BUTTON, 31, 2, 8, 1, "&Bad");
            gui_control(w, 5, GUI_CANVAS, 1, 4, 10, 3, "");
            memset(row, 5 * 757, 20);
            for (int y = 0; y < 14; y++) {
                gui_dots(w, 5, 6, y, 30, row);
                gui_dots(w, 5, -1, 14 + y, 9, row);
                gui_dots(w, 5, 55, 28 + y, 60, row);
            }
            gui_control(w, 7, GUI_CANVAS, 21, 4, 16, 3, "");
            for (int x = 0; x < 3; x++) {
                for (int wide = 1; wide <= 8; wide++) {
                    gui_fill(w, 7, x + 30 * x, 4 * wide, wide, 2, MAGENTA);
                }
            }
            while (gui_wait(&e, -1) > 0 && e.kind != GUI_CLOSE) {
                if (e.kind != GUI_CLICK) {
                    continue;
                }
                if (e.id == 2) {
                    text = gui_load("Helpers", "C:\\T\\A.CSV", 1000, &length);
                    if (text) {
                        at = text;
                        strcpy(say, "");
                        for (int more = 1; (more = csv_read(&at, word, 20)) >= 0; ) {
                            strcat(say, word);
                            strcat(say, more ? "+" : "/");
                        }
                        gui_text(w, 1, say);
                        free(text);
                    }
                } else if (e.id == 3) {
                    csv_write(say, "a \"b\", c");
                    gui_text(w, 1, gui_save("Helpers", "C:\\T\\B.CSV", say, strlen(say)) ? "saved" : "not saved");
                } else if (e.id == 4) {
                    gui_help("CALC");
                } else {
                    gui_text(w, 1, gui_save("Helpers", "C:\\NO\\B.CSV", "x", 1) ? "saved" : "not saved");
                }
            }
            gui_end();
            return 0;
        }
        """;
}
