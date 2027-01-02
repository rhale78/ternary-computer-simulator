# Compliance determinations

This is an engineering record, not legal advice. The entries below were made one after the other, each with its date. The first is of 2026-12-24, when this was a private repository without outside users. The newest is the first section: it looks at everything again for a public repository.

## Public repository: determined 2026-12-26

**The event:** the source is offered to everybody on GitHub, free of charge. Each user runs it on their own computer. There is no hosted service, no account, no payment, no advertising. The project invites schools, so minors are expected.

| Question | Determination | Rests on |
|---|---|---|
| AI laws (SB 942 as amended, AB 2013, SB 243 and SB 1119, NY GBL Art. 47 and 48, CO SB 26-189 and HB 26-1263) | Do not apply | On that day there was no AI feature: no model was called, trained or included, and nothing answered in free text. (Since 2026-12-31 there is a small one, see below the tables.) Being public does not change that. The laws were last read for this file on 2026-12-24, and nothing in this change pointed to a new reading |
| Cookies, tracking, consent | The gate stays as it is. No sale or sharing, no advertising, no third party | The table below is complete. The maintainer gets no data from users: diagnostics stay in the database on the user's computer, and only after Accept. Since 2026-12-26 the question is also the first thing the Tab key reaches (`web/e2e/consent.spec.ts`) |
| Minors, COPPA | No duty found | COPPA is about collecting personal information from children online. This program collects none and sends none to the maintainer. Lesson progress stays on the computer. GitHub's issues are GitHub's service under its own rules (accounts from 13); the forms ask for no names of students |
| Content from the internet, for minors | Decided: the gateway stays off and its list empty after installation, and nothing in the lessons needs it. There is **no filter**, and the documents say so to teachers. Since later that day `-NoInternet` locks the gateway off for one run | [SECURITY.md](../SECURITY.md), [guide/teaching.md](guide/teaching.md). An adult has to decide about it, and on a pupil's own computer the pupil can start it without the lock and switch it on. A school with a duty to filter has to do that in its network |
| Encryption | There is none in this version, by a decision of the owner | See the entry [No encryption](#no-encryption) below. It is a cautious choice, not legal advice |
| Accessibility | Not a duty of this project found; done as good practice | In the United States the rule for public schools (ADA Title II, WCAG 2.1 AA) binds the school. Its dates were moved to 2027-04-26 (50,000 people or more) and 2028-04-26 (smaller). A school that makes the page part of a course will ask for it. What is known is in the next table |
| California AB 566 (browsers must offer an opt-out signal from 2027) | Not examined further | It is about browsers for the web that businesses offer. `BROWSE` runs in a simulated machine, sets no cookies and is not sold. The web page of TernarySim itself honours the signal |

**Accessibility, checked 2026-12-26** with the keyboard and a script in Chrome, not with a real screen reader and not by a person who uses one:

| Checked | Result |
|---|---|
| Names for screen readers | Every control in the four sections and the dialogs has one; pictures have a text; the language of the page is set |
| Keyboard | The privacy question comes first (repaired). Dialogs take the focus and give it back. The screen of TernDOS takes the Tab key for the machine, as it must; Ctrl+Alt lets go, and its name says so |
| Headings | The page had none of the first level (repaired) |
| Less motion | The setting of the system is honoured |
| **Known gaps** | The circuit drawing is a canvas: a screen reader gets the inspector's text, not the drawing. The screen of TernDOS is a picture, too. Contrast was not measured. No claim of conformity with WCAG is made |

**A package that only has to be started** (2026-12-31): `tools/package.mjs` can make one, with the .NET runtime inside. Making it changes nothing here. Publishing it would be "a build is distributed instead of source", so before the first one is offered for download, a dated entry has to answer: the licences (the runtime is under MIT, its texts and those of its parts go along in `licences`), the export rules for the encryption that is part of the .NET runtime, and what Windows and virus scanners say about a program without a signature. None of the three has been looked at yet.

**A page without a server** (2026-12-31): `tools/page.mjs` builds the simulator as a folder of files that runs in the browser of the visitor. Building it changes nothing here. Publishing it would be a hosted copy **and** a build instead of source, so before that a dated entry has to answer: the **licences** of what is in it (the .NET runtime and the fonts want their notices beside them), **minors** (still nothing is collected: the page asks no other address for anything, `web/tools/page-check.mjs` proves it, and what a visitor writes stays in their browser; whoever hosts the files sees the addresses of visitors, under its own rules), and the **privacy question** (it is there, with Accept and Reject, and controls the reports that are kept in the browser).

**A net that names a drawn digit** (2026-12-31): the sample `os/samples/DIGIT.C` is the first thing here that can be called an AI feature. What it does: the user draws on a pad of 81 by 81 dots, and 54 units with weights of -1, 0 and +1 say which of the ten digits it looks like. It runs in the simulated machine on the user's computer. Nothing is sent or kept.

| Question | Determination | Rests on |
|---|---|---|
| California AB 2013 (training data) | Does not apply, although a net was trained for this | The duty is about **generative** AI systems: ones that produce text, images, video or audio like their training data. This one produces one of ten digits. Its training data would be easy to tell: drawings invented by `tools/digit/drawings.mjs` in this repository, no person's handwriting and nobody else's collection |
| California AI Transparency Act (SB 942 as amended by SB 1000) | Does not apply | Also about generative systems; no content is generated that could need a label |
| SB 243, SB 1119, New York Art. 47 and 48, Colorado HB 26-1263 | Do not apply | No conversation |
| Colorado SB 26-189 | Does not apply | It decides nothing about a person |
| Minors, COPPA | No duty found | The drawing is in the memory of the simulated machine until the next one or the end of the program |

Read on 2026-12-31, a search with secondary sources and the text of the bill, not the codified sections: [AB 2013](https://legiscan.com/CA/text/AB2013/id/2910882), [Goodwin on AB 2013](https://www.goodwinlaw.com/en/insights/publications/2025/06/alerts-ai-californias-ab-2013-generative-ai-developers-show-their-data), [Latham & Watkins on SB 1000](https://www.lw.com/en/insights/2026/10/newest-slate-of-ai-laws-keeps-california-at-the-forefront-of-us-regulation). **Look again when** a net here produces text, pictures or sound, answers in words, learns from what users do, or judges a person's work.

**Look at all of this again when** a hosted copy is offered, money is taken, a program or build is distributed instead of source, an account or any upload to the maintainer is added, an AI feature is added, encryption is added again, or the gateway comes switched on.

Read on 2026-12-26: [Federal Register 2026-07663 on the ADA dates](https://www.federalregister.gov/documents/2026/04/20/2026-07663/extension-of-compliance-dates-for-nondiscrimination-on-the-basis-of-disability-accessibility-of-web) (search result only). The entry on COPPA is from general knowledge; the rule was not read.

## No encryption

Decided on 2026-12-26: this version of the project has none.

- **What is not there:** programs that open encrypted connections, web pages with `https:`, and any library of ciphers. `BROWSE` and `WEB` read `http:` only.
- **What is there:** check sums and hashes (CRC, SHA-256) and true random numbers from the host (port 97). They keep no message secret.
- **Why:** there are rules about passing on software that encrypts, and the owner does not want to depend on reading them correctly. This is a cautious choice of the owner. It is not legal advice and no finding about what these rules demand.
- **What follows for users:** everything a program sends to another computer can be read on the way. [SECURITY.md](../SECURITY.md) says so: never use a real password there.

Look at this again when encryption is added again, in a program of TernDOS, in the gateway or in the server.

## AI laws

**Fact everything below rests on:** TernarySim does not generate text, images, audio or video with a model, does not call a model, and has no chatbot. Until 2026-12-31 it had no AI feature at all; the digit sample of that day has its own entry above. The software was written with the help of an AI coding assistant; that is a way of making it, not something it does for its users.

| Law | Applies | Reason |
|---|---|---|
| California AI Transparency Act (SB 942, amended by AB 853 and SB 1000) | No | It covers whoever produces a publicly accessible generative AI system. There is none here. SB 1000 removed the size threshold, so this rests on the missing AI system and not on being small |
| California AB 2013 (training data transparency) | No | No generative model is trained or fine-tuned. The digit sample of 2026-12-31 is a classifier, see above |
| California SB 243 and SB 1119 (companion chatbots) | No | No conversational AI |
| New York GBL Articles 47 and 48 (AI companions) | No | No conversational AI |
| Colorado SB 26-189 and HB 26-1263 | No | No automated decisions about people, no conversational AI |
| Rules for minors in the laws above, COPPA | No | No conversation, no accounts, no personal data collected |

**Look at this again when** any of these is added: a call to a model (hosted or local), a tutor or assistant that answers in free text, generated images or sound, or training on user data. (The look before the first public release is the section above.)

Sources read on 2026-12-24, secondary only: [Morrison Foerster on SB 1000](https://www.mofo.com/resources/insights/261001-california-revamps-ai-transparency-requirements), [Eversheds Sutherland on SB 1000](https://www.eversheds-sutherland.com/en/spain/insights/california-modifies-ai-transparency-law-weeks-after-it-took-effect-what-sb-1000-changes), [Latham & Watkins on the 2026 session](https://www.lw.com/en/insights/2026/10/newest-slate-of-ai-laws-keeps-california-at-the-forefront-of-us-regulation). The New York and Colorado entries rest on the fact above, not on a new reading of those laws.

## Storage, tracking and consent

The app sets no cookies, loads nothing from other hosts, and has no analytics, pixels, embeds or advertising.

| Item | Where | Class | Before a choice | After Reject |
|---|---|---|---|---|
| `ternarysim.consent` | localStorage | strictly necessary: records the choice, version and date, expires after 12 months | written when the choice is made | kept |
| Window layout, view settings, circuit layout cache | localStorage, IndexedDB, local SQLite | functional: what the user set or asked for | yes | yes |
| Lesson progress, saved circuits, machine snapshots, breakpoints | local SQLite on the user's computer | functional | yes | yes |
| Serial cable to a second TernarySim | connection to 127.0.0.1 only, plugged in by the user; its choice is stored in the local SQLite | functional | yes, when plugged in | yes |
| Network between copies of TernarySim (added 2026-12-24) | connections to 127.0.0.1 only, off until the user chooses it. Sent: the own port and station number, and what programs in the simulated machines send each other, such as the name given with `NET NAME`, chat lines and files from a folder shared with `NET SHARE`. The choice is stored in the local SQLite (`network/plug`) | functional | yes, when plugged in | yes |
| Internet gateway (added 2026-12-25) | connections of this computer to addresses the user has listed, or to any public address if the user switches that on. Off and with an empty list until then. Sent: what the programs in the simulated machine send, and questions for names to the name server this computer uses. Its settings are stored in the local SQLite (`network/gateway`); the log of the last 500 connections is in memory only | functional | yes, when switched on | yes |
| `ternarysim.book` (added 2026-12-26) | localStorage | functional: theme, size of the letters, space between lines, kind of letters and a bookmark, if the reader puts one. "Forget everything" under "Reading" deletes it. Opened as plain files, the browser keeps it for that folder | only when the reader chooses something under "Reading" | yes |
| Client diagnostics (frame rate, errors) sent to this app's own server at `/api/diagnostics` | local SQLite | not essential | never | never, and existing ones are deleted |

The pages of the book at `/book/` ask no question, because they have nothing to ask about: no diagnostics, no cookie, no request except for their own files. Their policy forbids every connection, and `tools/book/test` searches the scripts for one. **Look at this again when** the book gets a new storage key, an embed, a script from elsewhere, or anything that is sent.

- The first page view shows Accept and Reject with equal weight. Nothing else counts as consent.
- Global Privacy Control counts as Reject without a click, in the browser and again on the server (`Sec-GPC: 1`).
- The choice can be changed from the footer at any time.
- The record has a separate `advertising` category that is always false. There is no advertising.

**Laws considered.** California's CCPA rules cover businesses over certain sizes that sell or share personal information; this app does neither. The gate is there because it is this project's own rule for every web app. The rules in force since 2026-01-01 ask for symmetrical choices, which is why both buttons look the same.

**Proof in the code:** a unit test fails the build when anything outside the consent gate can send diagnostics or load a third-party script, and a browser test checks the requests and the storage after Reject, after Accept, and with the privacy signal set. The server also sends a content policy with every page that makes the browser block scripts, pictures and requests to any other host.

**The network and the serial cable** (2026-12-24): neither can reach another copy of TernarySim on another computer. (Programs can reach other computers only through the internet gateway, see below.) There is no address to enter, only a port, and the address 127.0.0.1 is fixed in the code. Look at this again when that changes: people on different computers could then write to each other, which raises questions of its own (minors, content of others, security of a share without a password).

**Watching from the local network** (2026-12-25): with `--network`, off by default, other computers on the same network can open the page and watch. Nothing about the determinations above changes: still no AI feature, no advertising, no third party, no sale or sharing, and no public offering. Each browser is asked for its own choice and keeps its own record; settings and layout stay in that browser. Diagnostics of a viewer go to this app's own server, only after Accept. Private addresses only, so this is not a public release. Look at this again when the page can be reached from the internet, or when viewers can write anything that others see.

**The internet gateway** (2026-12-25): a switch on the page of the host lets programs in the simulated machine open connections to other computers. What was determined:

- While it is off, nothing goes out: the gateway is not joined to the network and opens no socket. It is off after installation, and damaged settings mean off.
- The web page itself still loads nothing from other hosts and sends nothing to them. The gateway is part of the server and is no tracker: it sends nothing of its own, no identifier, no report. The consent gate and its proof are unchanged.
- The other side sees the internet address of the user and whatever the program sends. The page says so where "any public address" is switched on.
- AI laws: unchanged, there is still no AI feature. CCPA: unchanged, no business that sells or shares personal information, no advertising. These rest on the readings above; no law was read anew for this entry.
- Minors: whoever uses the page can switch the gateway on, and there is no filter for content. That is acceptable for a private project on the computer of its owner. It was decided anew for the public repository, see the first section.

Look at this again when the gateway shall accept calls from outside, when it is on by default, when a program with a fixed target of its own (update check, news, shared scores) comes with TernDOS, when a browser or chat program comes with TernDOS, when the log is stored, and before the first public release.

**The browser of TernDOS** (2026-12-26): `BROWSE`, and `WEB`, which is the same with a window, are programs inside the simulated machine that show web pages. All that is said here of `BROWSE` holds for both. The entry above asked for a new look when it comes. What was determined:

- **What it sends, and to whom:** only to the server whose address the user typed, chose as a link or bookmark, or sent a form to, and to servers this one redirects to (at most 9). Sent are the address of the page, the name of the server, `User-Agent: BROWSE/1.0 (TernDOS)`, which kinds of content it takes, and the fields of a form the user sends. No referring page, no identifier, nothing about the user or their computer, no report to anybody. The server also sees the internet address of the host computer.
- **Nothing by itself:** no home page on the internet, no frames or prefetching, no pictures unless the user has asked for them (see below), and no automatic forwarding by the page (it becomes a link). A page therefore cannot load a tracker through this program unless the user asks for its pictures.
- **What it stores:** bookmarks in `C:\BOOKMARK.HTM` on the simulated disk, only when the user makes one, and files the user saves. The list of visited pages is in memory and ends with the program. It has no cookies and no cache on the disk.
- **http only:** pages with `https:` are refused. What is fetched and sent can be read on the way, and the help says so.
- **AI laws:** unchanged. `BROWSE` is not an AI feature: it shows text that others wrote, and generates none. A page can lead to an AI service of somebody else; without scripts and cookies few of them work.
- **The consent gate** is unchanged. It belongs to the web page of TernarySim, and nothing of `BROWSE` runs there or stores anything there.
- **Minors and content:** there is no filter. What can be reached is decided by the list of the gateway, which is empty at first. The decision named above, before a public release or use in a school, now weighs more, because reading web pages has become easy.
- **Not checked:** no law was read anew for this entry. It rests on the facts above and on the earlier readings. Whether rules for browsers apply, such as California's AB 566 on opt-out signals from 2027, was not examined. `BROWSE` sends no `Sec-GPC` signal.

**Pictures in pages** (2026-12-26). The entry above asked for a new look when pictures load by themselves. What was determined:

- **Off as delivered:** a picture is fetched after a click or Enter on it, or with Ctrl+P in `WEB` for all of a page. The setting "Pictures at once" is off until the user switches it on.
- **What is sent:** the same as for a page, and nothing more: no referring page, no cookie, no identifier. But each server learns the internet address of the host computer and that the page is being read now. The help pages and "About Web" say so.
- **With "Pictures at once"** only the server of the page itself is asked, also after a redirect. So a third server learns nothing without a key or click of the user. With Ctrl+P third servers are asked, too.
- Pictures of at most 3 points in a direction, whose only use is to count readers, are neither fetched nor shown when the page gives their size. Without a size they look like any other picture.
- Pictures stay in memory and end with the program; nothing goes to the disk.
- The setting is a line in `C:\BIN\WEB.INI` on the simulated disk.
- **Not checked:** no law was read anew for this entry. It is `BROWSE` and `WEB` as clients of other people's pages; the consent gate of TernarySim's own web page is unchanged.

Look at this again when `BROWSE` gets cookies, scripts, pictures of other servers that load by themselves, stored passwords or a stored history, a home page or search service on the internet, or any identifier in what it sends; and before the first public release.


**Look at this again when** any tracker, advertisement, embed, third-party script, new storage key, account or remote hosting is added.

Sources read on 2026-12-24, secondary only: [Greenberg Traurig on the 2026 CCPA regulations](https://www.gtlaw.com/en/insights/2025/9/revised-and-new-ccpa-regulations-set-to-take-effect-on-jan-1-2026-summary-of-near-term-action-items), [Alston & Bird on opt-out signals](https://www.alston.com/en/insights/publications/2026/08/california-privacy-opt-out-signals-data-brokers).
