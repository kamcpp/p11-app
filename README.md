# p11-app

P11's desktop app, made in Unity 6000.6.9f1: the submodule `clients/desktop` of the p11 repo
(ADR-0287). Sign in with P11's credentials, watch every live and past Match, and open one in the Stadium
Viewer. macOS first; Windows and mobile next. For the direct downloads, and later Steam.

The design of record is p11's wiki (`llm-wiki/wiki/`): the decisions ADR-0287 to ADR-0297 and the
architecture page's "The p11-app" section.

## What it is

- **Sign-in** (P11's credentials, no sign-up; a server field, the plane by default, ADR-0293). The refresh
  token is kept in the OS's secure store (the macOS Keychain first, ADR-0292): signed in before, the app
  opens on Watch.
- **Watch**, as the web app's: live and past Matches, the User's own first, paged, in parts, searched.
- **The Stadium Viewer**: the earlier lab's stadium, footballers, referees and ad boards, moved onto P11's
  engine; it does everything P11's web viewer does, no web interface needed (ADR-0294).
- **The protocol layer** (ADR-0289): gRPC-web for the live API (C# generated from p11's `proto/`), REST over
  HTTPS for the rest, behind interfaces the pages and the viewer use, so they are tested against fakes.
- **The ads** on the stadium's boards come from P11's ad-service (ADR-0290, ADR-0291).
- **The pages** are UI Toolkit, with the web site's palette, logos and square corners until the app has its
  own look (ADR-0295).

## Where it came from

Imported from the earlier lab's three Unity copies of the Stadium Viewer, each file from the copy that
changed it last, cleaned to desktop and mobile (ADR-0288, ADR-0296): see
[IMPORT-MANIFEST.md](IMPORT-MANIFEST.md). The lab's repos are read only; P11 is where the app changes now.

## Working on it

- Git LFS holds the binary assets (`.gitattributes`); install it before cloning.
- Open the folder in Unity 6000.6.9f1. From p11's root, `make app-macos` builds the `.app` into `Builds/`
  after the client check and the EditMode tests (ADR-0297, to come in step 1.6.8).
