# Lab 6: Virtual memory

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Copy `code/pages.asm`. It has `.equ PAGES, 8` and `.equ FRAMES, 3`. Run with `tern run --bare pages.asm`. The letters on the screen are the pages that came in.

## 1. The base

1. Run it unchanged. Instructions and cycles: ______
2. Count the letters on the screen (one for each page that came in). How many page-ins? ______
3. Which page is thrown out by the first miss after the frames are full? ______

## 2. The cliff

Change `PAGES` to 2, 3, 4, 5, 6 and fill the table (instructions, cycles, page-ins).

| PAGES | Instructions | Cycles | Page-ins |
|---|---|---|---|
| 2 | | | |
| 3 | | | |
| 4 | | | |
| 5 | | | |
| 6 | | | |
| 8 | | | |

4. Between which two rows does the cost jump? ______
5. Instructions per page-in at 8 pages: ______
6. What is the working set of the program? ______

## 3. Fewer and more frames

Change `FRAMES` to 2 (with `PAGES` 8).

7. Instructions ______ cycles ______ page-ins (count the letters) ______
8. Is the cost very different from three frames? Why, when the loop needs eight pages anyway? ______

Now try `FRAMES` 4, 5, 6, 7 and 8.

9. Cycles and page-ins for each: ______ Does every new frame help? At which number does the cost fall, and why only there? ______
10. Belady's anomaly says that with first-in-first-out more frames can mean **more** page-ins. Can the loop of this sample ever show it? ______ Try the order of pages 1, 2, 3, 4, 1, 2, 5, 1, 2, 3, 4, 5 by hand with 3 and with 4 frames: how many page-ins? ______

## 4. Policy

11. In `pages.asm`, find where the program chooses the page to throw out. Write the rule in one sentence: ______
12. The hardware page gives two exercises. Choose the second (throw out the page that came last). Write how many page-ins you expect for this loop of eight pages and three frames: ______ and one loop for which the rule is worse than first-in-first-out: ______
13. The trap count of the sample is 41: 16 for data, 17 for code, 8 for the first store to a page. Why are there 17 for **code**? ______

## 5. What TernDOS does not do

14. TernDOS uses the same guard but no demand paging. What happens when a program uses an address it does not own? ______
15. Why is it easy for a TernDOS program to have a block of **contiguous** memory, and what does that make hard? ______

## Hand in

The sheet and the table.
