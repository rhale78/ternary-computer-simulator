# Week 7: HTTP, the web by hand

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A web page is a letter over a telephone call. What does the letter look like, and what does the server have to refuse?

> **Notes.** Reading: [The Internet](../../../book/3-programming/internet.md), "A web page by hand"; `HELP HTTPD` on the machine. Lab: [Lab 7](../labs/07-http-the-web-by-hand.md). Programs: `webget.c`, the pages in `code/web/`. Everything happens between the two machines. No page is fetched from the real Internet.

## Try it first

`HTTPD` shows the folder `H:\WEB` on station 1. From station 2 `WEBGET` asks for the front page. What are the parts of the answer?

```text
H:\>webget 10.18.0.1 /
HTTP/1.0 200 OK
Server: TernDOS
Connection: close
Content-Type: text/html; charset=utf-8
Content-Length: 92

<h1>Hello</h1>
<p>This page comes from a ternary computer.
<p><a href="about.htm">about</a>

[207 bytes came back]
```

> **Notes.** The first line is the **status line**: version, number, words. Then the **head**: lines `Name: value`. Then an empty line. Then the **body**. The program counts the bytes that came back: 207 = the head (115 bytes) plus the body (92, as `Content-Length` said).

## The request

`WEBGET` sends this, line by line, each ending with `\r\n`:

```text
GET / HTTP/1.0
Host: 10.18.0.1

```

- The **method**: GET asks for the page, HEAD asks for the head only.
- The **path**: `/` is the front page.
- `Host`: which site, because one computer may serve several.
- An empty line ends the head.

All of it is plain text. A person could type it with `TELNET`.

> **Notes.** The request is built in `webget.c` with `snprintf`. HTTP/1.0 with `Connection: close` is what `HTTPD` answers; HTTP/1.1 and `BROWSE` use the same lines with a few more fields. The statement "a person could type it" is the point of week 8.

## The answer

| Status | Meaning |
|---|---|
| 200 OK | here is the page |
| 404 Not Found | there is nothing at that path |
| 405 Method Not Allowed | the server does not know that method (a `POST` got this) |

```text
H:\>webget 10.18.0.1 /nothere.htm
HTTP/1.0 404 Not Found
Server: TernDOS
Connection: close
Content-Type: text/plain
Content-Length: 14

404 Not Found

```

`Content-Length` says how many bytes the body has, so the receiver knows where it ends. `Connection: close` says the call ends after this answer.

> **Notes.** `HTTPD` without `/P` knows only GET and HEAD ([13-internet.md](../../../spec/13-internet.md#part-a-the-machine)). Other status numbers exist (301 moved, 500 server error) and `BROWSE` follows up to 9 redirects; this server does not send any. Do not list all status codes: ask the students to find the three that this server uses (200, 404, and 405 for any method other than GET and HEAD, found in lab 7).

## HEAD

HEAD gives the same head, no body. It is the cheap way to ask "how large is it? has it changed?":

```text
H:\>webget 10.18.0.1 / HEAD
HTTP/1.0 200 OK
Server: TernDOS
Connection: close
Content-Type: text/html; charset=utf-8
Content-Length: 92


[115 bytes came back]
```

115 bytes instead of 207. The `Content-Length` of 92 is sent, but the 92 bytes are not.

> **Notes.** Ask the students what the number tells a program that wants to download a large file and must have room first.

## The path must stay in the folder

The server shows one folder. A request for `/../secret.txt` tried to climb out of it. The answer is the same as for a page that does not exist:

```text
H:\>webget 10.18.0.1 /../secret.txt
HTTP/1.0 404 Not Found
Server: TernDOS
Connection: close
Content-Type: text/plain
Content-Length: 14

404 Not Found

```

The function `path_inside` in `os/lib/path.c` decides. It does not look for bad names; it says what a **good** name is and refuses everything else: an empty name, `.`, `..`, a drive, a wildcard, the names of devices.

> **Notes.** The rule of the book: "a list of bad things is never complete". The 404 is the same whether the file does not exist or it is outside, so the client learns nothing about what is there. Hidden files and everything below hidden folders are answered as if they were not there ([network.md](../../../hardware/network.md#the-programs)). The test of this slide is on one request only; the lab asks the students to try three more.

## Binary and ternary

| | Binary computers | This machine |
|---|---|---|
| Text | UTF-8 bytes | one byte in a tryte, packed on the wire |
| `Content-Length` | counts bytes | counts bytes, not trytes |
| A file of text | the same bytes on disk and wire | files of bytes and most texts take four trytes on the wire for seven, when both stations know that form |

> **Compare with binary.** HTTP does not care about the number system, and the machine does its best to hide it: the `Content-Length` of 92 is **bytes**, and the page is stored in trytes. Where the binary and ternary views differ is the **disk** and **memory**, not the protocol. This is the right place to say that the same protocol on a ternary machine and a binary one is a good test of whether it is really independent of the machine: HTTP passes the test, a protocol that sends a C `int` does not.

> **Notes.** "Four trytes for seven" is from [network.md](../../../hardware/network.md#the-programs) about `NET COPY`; for HTTP the library packs by itself and the student sees nothing of it.

## Summary

- HTTP is a request (method, path, head, empty line) and an answer (status, head, empty line, body).
- `Content-Length` tells where the body ends; `Connection: close` ends the call.
- A server must refuse every path that leads outside its folder, and say nothing about why.
- The protocol is text. Anybody on the wire can read it. That is next week.

> **Notes.** Week 8: what clear text gives away, and what to do about it.
