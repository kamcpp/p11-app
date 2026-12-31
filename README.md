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
- **The pages** are UI Toolkit, with shared desktop and phone controls in `Assets/P11/App/Kit.cs` (ADR-0295).

## App shell and shared UI (V5.1–V5.7)

`AppFrame` stays mounted across signed-in page changes. The desktop rail exposes all seven
destinations. At 1,040 layout points or less, the dock shows Watch, Clubs, Leagues, Market
and More. Invitations, Wallet and Account are in More. The bell opens a scrollable notification
list. Both sheets use the shared dialog focus rules. Switching between dock and rail closes any
open sheet and retains the current section. The stadium keeps its own controls.

The page layer owns safe-area padding. On short screens Watch scrolls its search and filters
with the results so a full card can be brought into view. Test at 320 × 480 and 568 × 320,
at the 1,040/1,041 breakpoint and with a desktop height under 454 points for rail scrolling.

`P11Design.Configure` sets up the runtime panel and offline type fallback. The panel theme imports
`Resources/P11/Tokens.uss` and `Dropdown.uss` so Unity's native menus share the V4.9.2 tokens.
`P11Design.Apply` installs `App.uss`, `Components.uss` and `Screens.uss` on the document. Open dropdowns show the
selected row, wrap long labels and fit up to eight whole rows inside the safe area. Arrow keys
move from the checked row. Submit commits and Cancel keeps the original value. A panel resize
dismisses the menu, while safe-area changes refit it. Rows start at 50 points
to keep the 48-point minimum after pixel rounding.

V5.7 matches the V4.9.2 layouts using the available panel width. The roster becomes a
table at 930 points. Tactics moves its Save button between the header and settings at 820
points. The player diagram labels each axis at 630 points and uses category keys below
that width. The same 25 ratings remain visible in the list. The shirt artwork, drill diagrams,
trophies, and token are under `Resources/P11/Art`. Numbers and controls remain native.
A cached club crest takes precedence over decorative banner artwork.

Use the Kit factories for actions, tabs, chips, headings and fields. Use `P11Icons.Action` for icon
buttons and `P11Icons.Of` for decorative icons. The 22-point glyph sits in a 48-point action target.
The phone class adapts spacing and type without shrinking shared tap targets.

Archivo carries display and section titles, Inter carries UI text and Kode Mono carries numbers.
The bundled fallbacks are Inter, Noto Sans Arabic and Noto Sans Japanese. Run the Unity EditMode
suite, including `DesignSystemTests` and `ComponentStateTests`, after changing these shared controls.

Keep controls mounted when refreshing a list so keyboard focus survives. Use `Kit.Busy` for pending
actions and `P11Motion.Enter` when showing a dialog, menu or notice. Entry takes 190 ms. The shared
theme checks the system animation preference at startup and when the app regains focus on macOS,
Windows, iOS and Android. The reduced-motion class skips entry and button transitions.

`AppDialog` keeps keyboard focus in the top dialog and restores the opener on dismissal. Desktop
forms start on a text field when available. Phones start on the title to avoid opening the keyboard.
Confirmation prompts focus No and decline duplicate requests while a question is pending.
Confirmed payments lock Pay, Cancel and the inputs while keeping the invoice scrollable. A failed
request reveals the error and restores the previous field states for retry. Short dialogs measure labels at runtime.
Short labels sit beside their fields and longer labels use the full line above the input. The
scroll indicator appears when the invoice extends below the viewport.

Cancel before settlement says nothing will be paid. After a successful Wallet transfer and a
failed purchase, the prompt reports the verified amount. If the Club already had funds it
identifies the transfer separately. An unconfirmed transfer or failed refresh prompts the user
to check both balances. Cancelling does not reverse a completed transfer.

Cup entry clears the old invoice immediately on a team change. Pay remains disabled until the
current selection has a nonnegative integer fee from the price list. Only an explicit zero is
free. Failed lookups leave Cancel available. The confirmation binds the displayed fee, the
paying Club and the Team to enter. A different selection requires a new confirmation.

Team creation, youth teams and signings use the same price-list check. Market offers require
a nonnegative asking price. Missing prices leave Pay disabled and Cancel available.

Use `PaymentDialog.ShowForm` for payments with local validation. The reader runs before
confirmation and again on Yes, so it must have no network side effects. Submit uses that
snapshot after settlement. Friendly errors appear beside the field in the scrollable body.
Only the latest Bot lookup can fill the condition, and typing overrides a pending lookup.

Pay stays disabled while balances load. The warning above the actions shows any shortfall.
Settlement reads balances again before transferring the full amount needed by the Club,
earned Tokens first. If a submission fails, the invoice refreshes before retry. A missing
balance blocks paid requests without showing a stale or invented balance.

Bot condition accepts a whole percentage from 10 to 100 with one optional trailing percent
sign. The generated Market listing and offer readers use `Invoice.ReadPrice`, the same
nonnegative integer check as the price list. Regenerate with `scripts/app/gen-api.mjs`
in the parent P11 project when the REST models change.

The `--selection` color is translucent because Unity draws it over text. Check the rendered result
on desktop and phone after changing this token.

### Responsive pages and match viewer

Sign-in and featured Watch cards sample the illustration regions of the V4.9.2 artwork.
Keep the source framing when replacing those textures. Fields, labels, scores, team flags
and actions are UI Toolkit elements. Watch keeps focus on a match by ID across refreshes.
Use `Kit.Scroll()` for an inner panel and `Kit.Page()` for a scrolling page.

Tactics uses the configured formation and slot IDs. Each shirt is a native dropdown.
The profile diagram and its grouped bars follow the ability configuration order.
When reviewing the layout, include a five-player line, duplicate player names, long club
names and a full set of 25 ratings.

On phones the stadium runs in landscape. The top strip reserves space for Commands
only when available. Replay controls occupy the lower left. Keep the possession card
and mini pitch clear of that area. The scoreboard uses the stadium's existing kit clash
rule. Test a two-digit score, cautions, an open inspector and both side panels together.
Check rotation, the software keyboard, touch and the moving stadium on a device.

## Where it came from

Imported from the earlier lab's three Unity copies of the Stadium Viewer, each file from the copy that
changed it last, cleaned to desktop and mobile (ADR-0288, ADR-0296): see
[IMPORT-MANIFEST.md](IMPORT-MANIFEST.md). The lab's repos are read only; P11 is where the app changes now.

## Working on it

- Git LFS holds the binary assets (`.gitattributes`); install it before cloning.
- Open the folder in Unity 6000.6.9f1. From p11's root, `make app-macos` builds the `.app` into `Builds/`
  after the client check and the EditMode tests (ADR-0297, to come in step 1.6.8).
