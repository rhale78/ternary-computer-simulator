# Worksheet 13: The board

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

1. Match the chip to its job. Draw a line, or write the letters.

   | | |
   |---|---|
   | A. U1 | 1. copies memory by itself |
   | B. U7 | 2. the processor |
   | C. U8 | 3. memory that only reads |
   | D. U12 | 4. files |
   | E. U19 | 5. the picture |

   ______

2. Draw the board with the processor in the middle, the bus as a line, and at least five other chips on it.

   *Room to draw: 8 cm*

3. You press a key. Put these steps in order: (a) the processor reads the key; (b) the keyboard port U11 gets the key; (c) the interrupt controller asks the processor for attention; (d) the video chip shows the letter.

   ______

4. `PS` shows three programs called `COMMAND`. Why three?

   ______

## Check-up

5. How many chips are the RAM banks of the lower memory? ______

6. What does an interrupt controller do? ______

7. Is the board real or simulated? ______

## Answers

1. A–2, B–3, C–5, D–4, E–1.
2. Any drawing with the processor, the bus, RAM, ROM, video, keyboard and disk, joined by the bus.
3. (b), (c), (a), (d).
4. One for each of the three screens.
5. Three: U4, U5 and U6. (The upper memory has three more: U20 to U22.)
6. It collects the calls of the chips that need attention and passes them to the processor one at a time.
7. Simulated: a program draws and computes all of it.
