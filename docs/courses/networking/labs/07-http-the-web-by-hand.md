# Lab 7: HTTP, the web by hand

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/webget.c`, `code/web/index.htm`, `code/web/about.htm`, `code/secret.txt`. Put `web` and `secret.txt` into the shared folder of station 1 (so that they are `H:\WEB` and `H:\SECRET.TXT`).

## 1. Serve

On station 1 type `HTTPD H:\WEB &`. On station 2 compile `WEBGET` and run `WEBGET 10.18.0.1 /`.

1. The status line: ______ The four lines of the head: ______
2. How many bytes does `Content-Length` say? ______ How many bytes came back in all? ______ What is the difference? ______ (Count the lines of the head.)
3. Run `WEBGET 10.18.0.1 /about.htm`. How does the `Content-Length` change, and why? ______

## 2. What is not there

4. `WEBGET 10.18.0.1 /nothere.htm`. Status: ______ Body: ______
5. `WEBGET 10.18.0.1 /../secret.txt`. Status: ______ Is `SECRET.TXT` there? ______ How do you know the file was not sent for another reason? ______ (Think: what would you try to prove that the server refuses, not that the file is missing?)
6. Try three other ways to climb out: `/..\secret.txt`, `//secret.txt`, `/web/../secret.txt`. The statuses: ______ ______ ______
7. `path_inside` lists what a good name is. Why is that better than a list of bad names? ______

## 3. Head

8. `WEBGET 10.18.0.1 / HEAD`. How many bytes now? ______ What did you save? ______ When would a program ask for HEAD? ______

## 4. By hand

9. Write on paper the exact bytes of the request that `WEBGET` sends for `/about.htm`, each line with its end `\r\n`. ______
10. Change `WEBGET` so that it also prints the **status number only** as a separate line `status: 200` before the page. Which lines? ______ Test with `/` and with `/nothere.htm`. ______
11. Which methods does `HTTPD` know? ______ What would a client get for `POST`? (Try it with `WEBGET 10.18.0.1 / POST`.) ______

## Hand in

The sheet and the changed lines.
