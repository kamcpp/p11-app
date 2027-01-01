# p11-app

P11's desktop app, made in Unity 6000.6.9f1: the submodule `clients/desktop` of the p11 repo
(ADR-0287). Sign in with P11's credentials, watch every live and past Match, and open one in the Stadium
Viewer. macOS first; Windows and mobile next. For the direct downloads, and later Steam.

The design of record is p11's wiki (`llm-wiki/wiki/`): the decisions ADR-0287 to ADR-0297 and the
architecture page's "The p11-app" section.

## What it is

- **Sign-in** uses P11 credentials and keeps the refresh token in the OS secure store
  (macOS Keychain first, ADR-0292). Desktop remembers the last successful server. Phones use
  prompteleven.com and Android protects the session through Keystore.
- **Home** opens after sign-in or session restoration. The existing `/clubs` route serves Home.
  Unity manages the first club returned by the server, currently the oldest by creation time.
  Other clubs remain on the account. The selected club keeps its existing teams and can recover
  a missing first team. Home shortcuts open its main team. Wallet totals and history include
  the personal Wallet and the selected club only. New managers can create a first club with one squad.
- **Watch**, as the web app's: live and past Matches, the User's own first, paged, in parts, searched.
- **The Stadium Viewer**: the earlier lab's stadium, footballers, referees and ad boards, moved onto P11's
  engine; it does everything P11's web viewer does, no web interface needed (ADR-0294).
- **The protocol layer** (ADR-0289): gRPC-web for the live API (C# generated from p11's `proto/`), REST over
  HTTPS for the rest, behind interfaces the pages and the viewer use, so they are tested against fakes.
- **The ads** on the stadium's boards come from P11's ad-service (ADR-0290, ADR-0291).
- **The pages** are UI Toolkit, with shared desktop and phone controls in `Assets/P11/App/Kit.cs` (ADR-0295).

## Manager navigation and shared UI

The signed-in `AppFrame` keeps five destinations on both the desktop rail and the dock
at 1,040 layout points or less. Home shows the current fixture, team shortcuts and
outstanding decisions. With at least 900 layout points of dashboard width, Home also
shows up to five teams around the club in its division and up to three scheduled games
after the featured match. Club activity opens by default at this width and stays
collapsed on smaller screens until expanded. It includes the last result, cups and friendlies.
The header keeps the club name, Wallet, notifications and Account in reach.
Feedback uses one row below the header. The bell retains the full text.
Switching destinations restores the previous task. Tap the active destination again to
open its root. Explicit links still open their requested route. Signing out clears this state.
The Wallet icon opens personal and club balances directly. Larger headers also show
a token total that opens the breakdown. On phones, expand Move Tokens or Invest to
show the form. One-time and monthly reviews repeat the base Tokens and estimated bonus
for the entered amount. The monthly cap limits the estimate. The remaining allowance
is known only when the service credits the purchase. The ledger shows 15 changes per page. Back returns to the previous task.
Android Back closes the current dialog, menu or viewer before returning to the previous page or Home.

- Squad groups Players, Tactics and Training. Search by shirt, name or role.
  Filter the lineup or sort by condition and score. Compare opens the current lineup
  and suggests fit bench players in the same role first. Change either player independently.
  The dialog shows the active formation, slot and saved or draft status. Tap either player
  for a read-only profile without losing the comparison. It compares up to four abilities,
  prioritizing shared ratings and the lineup position’s configured weights. Roster ratings
  remain available if the configuration request fails. Use in draft changes the pitch.
  Save submits the draft. Home checks starters against that draft and reports squad-wide
  forfeit risk first when fewer than 11 players are fit. Open positions link to Tactics.
  Home confirms readiness only after verifying all 11 distinct starters and their condition.
  Training flags unsaved changes and identifies fit draft starters missing from the
  selected group. Saving refreshes the starter preset and preserves custom groups.
  Training keeps the purpose selector and drill list in sync. The planner uses the
  configured time limit and objective. It looks up the success reward using the
  drill configuration’s earnings key and the current win amount from the prices
  response. If the lookup fails, the drill stays available without a numeric quote.
  The clock uses the start and end times returned by the service. Each result keeps the
  target, players, roles and conditions from submission. The saved lineup reflects changes
  only after Save. Participant links open current profiles. A wide view shows the lineup
  and participants beside the result. Check rewards reads the drill again while settlement
  is pending. The response supplies settlement status without amounts. Earlier settled results
  stay accessible for this team during the current sign-in.
- Matches groups My matches, Watch and Friendlies. Play on My matches opens a choice
  between inviting another team and playing a bot. The red dot on Matches and Watch
  indicates live games. The original `/watch` and `/invitations`
  routes still work. In a single column, My matches shows the next two fixtures first.
  Expand Upcoming for the full list. The badge counts invitations awaiting your reply or confirmation.
  Friendlies groups received and sent invitations. Tap a row to show its actions on phones.
  Arrange a friendly and Check fixtures stay available even when the inbox is empty.
  Watch opens to All. Mine combines with the selected match type and is hidden when
  the account has no teams. Failed refreshes on Home and Watch label the last scores and show the local
  update time. Live substitutions require review of both players and recheck eligibility
  when the manager confirms.
- Competitions shows My league for the active club’s country and a Cups tab.
  Standings link to club fixtures
  and league-filtered Watch. Missing standings do not confirm a team's placement.
- Market groups Browse, Signings, Offers and Listings. Home highlights the first open
  bid it finds. Received shows pending bids as each listing loads. Sent shows receipts
  from this sign-in. Up to three listing reads run concurrently. Home can stop after
  the first bid on accounts with more than six listings. A number appears only after every relevant
  listing was checked and the response fell below the service limit of 200. An
  exclamation mark indicates a pending bid whose total is unavailable.
  Choose player in Listings to select an eligible squad member. The shared sale and
  loan forms estimate the fee and net proceeds at the asking price. Review listing
  shows the terms before posting and lets the manager return to the draft.

Circled **i** buttons explain the nearby control or the selected tab. Hover or focus
an icon to preview its tip. Click, tap or submit to keep it open. Use the same icon,
click outside, press Escape or use Android Back to dismiss it. The tip leaves the
current page and draft in place. Use a topic from `ManagerGuide` with `.Icon()` for
an inline button or the second argument to `Kit.Heading`. The same topic supplies
the short explanation and longer example in the searchable Manager’s handbook.
Open the handbook from first-club setup, Home, Account or stadium Settings.
Opening it during a live match leaves play running.

**Getting started** on Home tracks six optional steps. Review the squad, check a
saved formation with eleven distinct fit starters, save a non-empty instruction,
finish a drill, play a bot friendly and view a published league position. Opening
a payment form never completes a step. Expanding the checklist checks the current
friendly fee and outstanding drills. Hide it from the expanded list and restore
it from Home’s handbook. The club service stores completed steps and visibility per
account and team. Home and app focus refresh the checklist. The app merges old
device progress and retries unsent changes from the device cache after a connection
failure. Concurrent updates can add steps without clearing another device’s work.
Only an explicit hide or restore changes an existing visibility preference.
The app records drill completion when it receives a finished or settled result
during the sign-in. It cannot reconstruct earlier unobserved drills.

Opening Watch from Matches or a direct link keeps the previous page mounted. Use Back to return to the
same draft, filters and scroll position. Selecting another destination leaves that preview.
The red indicator covers public live games. Only your games are followed for notifications.
The stadium keeps its own controls. An existing account with multiple teams can select a
team from Squad or Matches. The first-club flow remains available on Home.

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
table at 1,100 points. Tactics keeps Save in the toolbar at all widths. The player diagram labels each axis at 630 points and uses category keys below
that width. The same 25 ratings remain visible in the list. The shirt artwork, drill diagrams,
trophies, and token are under `Resources/P11/Art`. Numbers and controls remain native.
Home, Matches, Watch, the viewer and standings prefer supplied team flags. A cached crest or
initials identify teams when no design is available. Country selectors keep national flags.

Friendlies count replies and confirmations owed by the manager. Each side can choose an external decision model before
kickoff. A failed settings request leaves the invitation pending. Permanent instructions are on
the manager’s player profiles. Timed instructions are available through Commands when supported by the active decision model.
Substitutions require a match roster and pitch data. Players already taken off cannot reenter.
Monitoring includes local device readings in live matches and replays, with decision service figures when available.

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
Confirmation prompts focus the safe choice and decline duplicate requests while a question is pending.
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

First-club setup quotes both the club and its first team. Club setup, first-team recovery,
signings, friendlies and Cup entry check the configured price again before settlement. A new
price, projected balance or Wallet funding split requires another confirmation. Missing prices keep Cancel available.
Market offers require a positive asking price. Any transfer to the club happens before the offer
is sent. The review shows the immediate transfer and the projected club balance if
the seller accepts. The seller must accept before the sale or loan completes.

Tactics drafts, drill progress and outgoing offer receipts live in memory for the current sign-in.
Offer receipts reflect the response at submission. They do not track later seller decisions.
The manager flow tests in `Assets/P11/Editor/ManagerFlowTests.cs` exercise these paths with
simulated HTTP responses and an offscreen UI Toolkit panel.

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

Tactics uses the configured formation and slot IDs. Each shirt opens a player picker
with separate bench and starter lists. Changed roles and players are marked on the pitch.
Vacancies remain visible and can be saved as part of a partial lineup.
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

### Optional GameAnalytics

Unity Package Manager pins the [GameAnalytics Unity SDK](https://github.com/GameAnalytics/GA-SDK-UNITY/tree/8.4.0)
to 8.4.0. A normal checkout has no keys and sends nothing. Keep the settings asset out
of v2 builds (ADR-0479). The Editor, batch runs, command-line test sign-ins and Intel
Macs skip collection. The bundled macOS native library is arm64 only.

For a configured build, open **Window → GameAnalytics → Select Settings** in Unity.
Add the target platform and its Game Key and Secret Key. Use a separate test game
for validation. The local `Assets/Resources/GameAnalytics/Settings.asset` is ignored
by Git. Unity bundles it in the player, so include only the intended game's SDK keys.
P11 creates the GameAnalytics object at runtime. Leave the scene unchanged.

In the built app, sign in and choose **Account → Optional analytics → Allow analytics**.
The expanded consent defaults to off, including for people who allowed the older
match-selection-only option. Each server and account has its own preference on the
device. Sessions start on opt-in, sign-in or restore and stop on backgrounding,
sign-out or withdrawal. The SDK uses its device identifier and device information.
Advertising ID tracking and automatic error submission are disabled. Keep names,
prompts, URLs, credentials, account IDs, match IDs and payment references out of events.

#### What the events measure

| Group | Interpretation |
| --- | --- |
| Account and onboarding | `FirstConsentedSession`, login or restore, first observed manual login, completed club and team creation, first fit saved lineup on Home, first live match played. First milestones are local to the account, server and device. Signup happens outside the client. |
| Screens | `Screen:Visit`, `Screen:Seconds` and `Feature:FirstVisit` by page or primary tab. Wallet, fixtures, league, cups and market sections are included. |
| Matches | `Match:Selected`, `Loaded` (seconds to first displayed frame), halftime, full time, abandonment, load failure, exit during load, early exit, buffering, stalls and disconnects split by Live and Replay. Watch seconds exclude pause, buffering, errors and time after full time. Playing requires an owned live match. |
| Performance and viewer | Unity startup to app Awake, stadium preparation in seconds, average viewer FPS, settings toggles including sound and mini pitch (radar), camera index, look, replay speed and seeking. |
| Management and player decisions | Tactics saved and formation changed. Mentality, substitution and live instruction submissions, accepted, rejected, failed and response time in ms. Persistent instructions saved or removed. Decision service settings, calls, answers, decisions used, input tokens, USD cost and mean and p95 latency in ms per observed own side at live full time. |
| Friendlies and competitions | Bot requests, invitations sent, accepted or declined, confirmations, withdrawals, friendly completions, fixture inspection, cup entry and league or cup matches played. |
| Training and market | Drill selection, start, completion, objective outcome and credited reward. Player views, signings, listings, offer submissions and acceptances. Rejection requires a returned rejection or an observed open offer changing to rejected. |
| Token economy | GameAnalytics Resource events use currency `Tokens`, item type `Economy` and a fixed item category. Credits and debits use Source and Sink. Transfers count once on the receiving side as a design event. Insufficient balance records the shortfall once per payment dialog. |
| Wallet | One-off and monthly checkout starts, plan setting and successful cancellation. EUR Business events and first or repeat purchase require a non-simulated one-off checkout matched to an investment credit by reference and exact cents. Recurring and unmatched credits only affect Token flows. |
| Acquisition | The first opted-in session reads a recognized `utm_medium` from the launch URL and reports platform and known installer. Unknown channels stay unknown. Optional `Assets/Resources/GameAnalytics/Campaigns.txt` lists approved campaign slugs, one per line, up to 32 ASCII letters, digits, underscores or hyphens. Only exact `utm_campaign` matches are reported. |

While opted in, the client checks the ledger on sign-in, resume, return to focus
and about once a minute. The first read establishes a baseline. The cursor and
up to 32 pending checkout hashes and amounts stay local. Withdrawal clears them.
A missing cursor beyond the latest 250 changes resets the baseline. This is
client-observed telemetry. Other devices can observe the same account activity.
Use the payment provider and server ledger for authoritative revenue, renewals
and activity outside the app.

To verify in a test game's live events, opt in, open Wallet, watch a live match
and leave a replay early. Check for one selection and load per viewing, watch
seconds and a replay early exit. Retry or change the delay without an extra
selection. Confirm a simulated checkout sends no Business event. Turn analytics
off and check that later screen and match actions send nothing.

### Playback and verification

The manager opens without building the stadium. The first match prepares the ground in stages.
The ground stays ready between matches. A low memory warning releases the hidden stadium.
If preparation fails, retry from the viewer or return to the manager. Live viewers can select
**30 seconds behind** in Settings. Commands are available only in the live view of your own team.

`P11.App` owns navigation and match requests. `P11.Stadium` builds and renders the ground.
Both reference `P11.Playback`, which owns the stream, buffering and presentation time. Use
`Displayed` for the overlay and `Latest` for live command checks. The protocol assembly stays
independent of Unity.

Before a release, run the following in a closed app checkout with the paired P11 backend,
Node.js, protoc, Python 3 and the project Unity version installed.

```sh
python3 scripts/check-release.py /path/to/p11
```

Set `UNITY` to the editor executable outside the default macOS Hub location. The check regenerates
both clients in temporary storage, verifies byte equality and runs the EditMode and PlayMode suites.
It fails on missing, empty, skipped or failing results. Each run writes fresh logs and XML under
`Builds/Checks`. The PlayMode flow uses offline services. Check shader warm-up, touch controls,
frame time and memory on the target hardware before shipping.
