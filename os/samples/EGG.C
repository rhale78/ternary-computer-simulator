/* EGG.C - an egg timer with a window. In WIN it is a window of the desktop, at the prompt one made of characters. */

#include <stdlib.h>
#include <stdio.h>
#include <dos.h>
#include <gui.h>

enum { LABEL = 1, SECONDS, START, LEFT, SAY };          /* numbers for the controls, as you like */

int window;
int length = 180;                       /* seconds */
int end;                                /* the time at which it rings, or 0 while it does not run */

void show(void)
{
    char say[40];
    int left = end ? (end - dos_millis() + 999) / 1000 : length;

    sprintf(say, "%d:%02d", left / 60, left % 60);
    gui_text(window, SAY, say);
    gui_value(window, LEFT, 100 * left / length);
    gui_text(window, START, end ? "&Stop" : "&Start");
    gui_enable(window, SECONDS, end == 0);
}

int main(void)
{
    struct gui_event e;
    int result;

    if (gui_start() < 0) {
        return 1;
    }
    window = gui_window("Egg timer", 30, 7);
    gui_control(window, LABEL, GUI_LABEL, 2, 1, 9, 1, "Se&conds");
    gui_control(window, SECONDS, GUI_FIELD, 11, 1, 6, 1, "180");
    gui_control(window, START, GUI_BUTTON, 19, 1, 9, 1, "&Start");
    gui_control(window, LEFT, GUI_BAR, 2, 3, 26, 1, "");
    gui_control(window, SAY, GUI_LABEL, 2, 5, 10, 1, "");
    show();

    while ((result = gui_wait(&e, end ? 200 : -1)) >= 0) {
        if (result == 0) {              /* nothing happened for 200 milliseconds */
            if (dos_millis() - end >= 0) {
                end = 0;
                dos_beep(880, 300);
                gui_message("Egg timer", "The egg is ready.", "&OK");
            }
            show();
        } else if (e.kind == GUI_CLOSE) {
            break;
        } else if (e.kind == GUI_CHANGE && e.id == SECONDS) {
            length = atoi(e.text);
            length = length < 1 ? 1 : length > 3600 ? 3600 : length;
            show();
        } else if (e.kind == GUI_CLICK) {
            end = end ? 0 : dos_millis() + 1000 * length;
            show();
        }
    }
    gui_end();
    return 0;
}
