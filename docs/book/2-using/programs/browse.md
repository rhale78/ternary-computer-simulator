# BROWSE: pages of the web

**Level:** Start to School.
**You need:** [chapter 4](../04-the-prompt.md). For pages of other computers also a network: [The Internet](../../3-programming/internet.md).

### BROWSE

**What it is for.** `BROWSE` shows pages of HTML: files of your disk, pages that another TERN-1 shows with `HTTPD`, and, when the owner of the host computer has allowed it, pages of the Internet. It shows what a page says, not how it was meant to look: headings, paragraphs, lists, tables, links and forms.

**Syntax.** `BROWSE [address | file]`

| Line | Does |
|---|---|
| `BROWSE` | its start page, a file of this computer. Nothing is fetched |
| `BROWSE ANNA/index.htm` | a page of station ANNA. `http://` may be left out |
| `BROWSE 10.18.0.2:8080` | a station by its address, at another port than 80 |
| `BROWSE C:\WEB\INDEX.HTM` | a file |

**The keys.** The mouse works for all of it, too.

| Key | Does |
|---|---|
| Tab, Shift+Tab | the next link or field, or the one before. The last row says where a link leads |
| Enter | goes there, presses a button, or sends the form from a field |
| Backspace, Alt+→ | back, and forward again |
| Space, Page Up, arrows, Home, End | move the page |
| Ctrl+L, Ctrl+O | asks for an address, or for a file |
| Ctrl+F, F3, Shift+F3 | finds a text, the next one, the one before |
| F5 | fetches the page again |
| Esc | stops a page that does not come to an end |
| Ctrl+S, Ctrl+T | saves the page, or what the chosen link leads to |
| Ctrl+D, Ctrl+B | makes a bookmark, shows the bookmarks |
| Ctrl+U | shows the HTML of the page, and the page again |
| F1, F10, Alt+X | help, menu, exit |

**Example.** `HTTPD` shows a directory, and `BROWSE` in the same machine reads it. `127.0.0.1` is always this computer, and it needs no cable. (The folder `C:\WEB` and its page were made for this example. To try it, first write a page of your own: `MD C:\WEB`, then `EDIT C:\WEB\INDEX.HTM`.)

```text
C:\>HTTPD C:\WEB &
C:\>BROWSE 127.0.0.1
```

```text
  File   Go   View   Help
 ◄ ► http://127.0.0.1/
──────────────────────────────── Anna's kitchen ────────────────────────────────
 Anna's kitchen                                                                ↑
                                                                               █
 What is in the cupboard today. The recipe for the soup needs all of it.       ░
                                                                               ░
 What      How much                                                            ░
 Potatoes  2 kg                                                                ░
 Leeks     3                                                                   ░
                                                                               ░
 [a pot on the fire]                                                           ░
                                                                               ░
 For how many? [4  ] [ Cook ]                                                  ░
 ...
 F1 Help  Tab Links  Enter Go  Backspace Back  Ctrl+L Address  F10 Menu
```

The picture of the page has become its text in brackets. The field can be written in where it stands, and `Cook` sends the form.

**Pictures.** A picture of the page shows as its text in brackets, `[colour steps]`. Press Enter on it and `BROWSE` fetches it and shows it on the whole screen; S shows it with more pixels. PNG, GIF and BMP work; JPG does not. Of a GIF that moves you see the first picture. The machine has 27 steps of each of red, green and blue, so the colours are a little different from the original.

**What it does not do.** There are no scripts, no colours or fonts of the page, no cookies, and no files in forms. Many pages of today are empty without scripts, and pages that want you to log in mostly need cookies. A `<textarea>` is a field of one row, where ↵ stands for a new line. Pages of more than 200,000 characters are cut, and a line at the end says so.

**What others learn about you.** A server gets the address of the page, the name `BROWSE/1.0 (TernDOS)`, and what you send with a form. It does not get the page you come from, and nothing about your computer. (On the Internet it also sees the address of the host computer, as with every connection.) Nothing is fetched that you did not ask for: a picture only when you press Enter on it (its server then learns your address, and when you read the page), frames never, and a page that wants to lead on by itself becomes a link that you can follow.

**What stays on the disk.** Bookmarks, in `C:\BOOKMARK.HTM`: one line for each, and `EDIT` can change or delete them. And what you save. Where you have been is only in memory and is gone when `BROWSE` ends.

**http only.** This version of `BROWSE` reads `http://`, not `https://`, and nothing is encrypted: everybody on the way can read along. Many websites answer with `https://` alone; then `BROWSE` says that it cannot read them. It asks before it sends a form to another place, and before a password goes over the network.

**Pages are strangers.** Whoever writes a page can write anything into it. So a page of the network cannot lead to files of your computer, cannot start a program, and cannot write a file: names for saving are proposed, and you decide.

**What can go wrong.**

| What you see | Why | What to do |
|---|---|---|
| `cannot be reached: nothing is plugged into the network socket` | there is no network, or the gateway is off | plug in a cable; for the Internet see [the guide](../../../guide/internet.md) |
| `cannot be reached: nobody listens at that port` | there is no server on that computer | start `HTTPD` there |
| `cannot be reached: the gateway does not allow that` | the name is not in the list of the gateway | the owner of the host can add it |
| `The server says: 404 Not Found` | the server is there, the page is not | look at the address |
| `[The connection has broken off: the rest is missing.]` | what came is shown | F5 |

### WEB

**What it is for.** The same browser with a window. In WIN it is in the group **Extras** as *Web*, and a double click on a `.HTM` file in Files opens it. At the prompt it works with windows of characters. Headings are bold, links blue, and the window can be made larger; the page is laid out again then. Pictures stay away until you click one, or press Ctrl+P to show all of them. The menu View has **Pictures at once**: they then come with the page, but only those of the server of the page itself.

**Syntax.** `WEB [address | file]`

**Keys.** Those of `BROWSE`. Ctrl+L or a click puts the cursor into the address in the first row; Enter goes there, Esc leaves it as it was. The bookmarks are the same file. Everything said above about strangers, http and what is kept holds for `WEB`, too.

**Exit code.** 0, 1 when no window can be opened, and 2 when there is more than one address.

**Try it.**

1. Write a page with `EDIT`, with a heading and a link to `C:\HELP\VIEW.TXT`. Open it with `BROWSE`. Does the link work?
2. Show the same page with `HTTPD` and open it as `127.0.0.1`. What happens with the link now, and why?

**Answers**

1. Yes: a page of your disk may lead to other files of your disk.
2. `BROWSE` does not follow it. The page comes from the network now, even if that is your own computer, and such a page may not lead to files.

Back to [the programs of `C:\BIN`](README.md).
