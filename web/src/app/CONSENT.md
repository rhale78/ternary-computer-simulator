# What this page stores and sends

Determination of 2026-12-24. Behaviour: docs/spec/06-web.md, "Diagnostics and consent". Checked by `consent.test.ts`,
`consent.guard.test.ts` (source scan, fails the build) and `web/e2e/consent.spec.ts` (real browser).

| Item | Where | Class | Written when |
|---|---|---|---|
| `ternarysim.consent` | localStorage | strictly necessary: the answer itself, 12 months | Accept or Reject |
| `ternarysim.settings` | localStorage | functional | the user changes a setting, closes the hints or moves a pane border |
| `ternarysim.layout` | localStorage | functional | the user changes panes |
| `ternarysim.book` | localStorage, pages at `/book/` (tools/book, 2026-12-26) | functional | the reader chooses something under "Reading" in the book |
| `ternarysim.layouts` | IndexedDB | functional: computed drawings of the circuit, the same for everybody, nothing about the user | the circuits view is open |
| `POST /api/diagnostics` | server on the same computer | needs consent, category `diagnostics` | only after Accept, never with Global Privacy Control |

In the page without a server (2026-12-31, `docs/simulator/in-the-browser.md`) there is one more:

| Item | Where | Class | Written when |
|---|---|---|---|
| `ternarysim`, stores `values` and `sectors` | IndexedDB | functional: what the server keeps in its files otherwise, which is drive C, circuits of the Lab, progress, memory maps, saved moments | the user writes a file, builds, learns or saves |
| `diagnostics` in the same database | IndexedDB, never sent | needs consent, category `diagnostics` | only after Accept, never with Global Privacy Control; Reject deletes it |

One answer counts for every open tab at once, and a page that stays open longer than its answer is valid stops and asks
again.

No cookies, no analytics, no advertising, no embeds, no request to another host. Fonts and icons are bundled. The
category `advertising` exists in the record and is always false.

Assumption, not verified against the statutes here: with no sale or sharing of data, only the user's own first-party
diagnostics are at stake. They are gated anyway.

**Look at this again when** someone adds a storage key, a third-party script, an embed, an advertisement, another
report to the server, or hosts the app for other people.
