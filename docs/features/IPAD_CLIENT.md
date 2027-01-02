# Emperor on iPad with a Windows opponent

**Proposed plan for [#1864](https://github.com/l5r-emperor-dev/l5r-emperor/issues/1864).**
The first release is a private two-player game. One player uses a native
C++ iPad app in landscape. The other keeps the released Windows game.
Either can create a room, share its code, bring a supported deck, finish
a match and offer a rematch with different decks.

Build the iPad client from scratch. Keep the existing referee, rules,
catalogue and Windows client. The first two experiments must answer two
questions before we invest in a full table. Does a hand of scanned cards
feel good on the intended iPad? Can that device complete a sealed deal
with the released game and reconnect during a decision?

## Prototype progress on 2 January 2027

[Implementation #1866](https://github.com/l5r-emperor-dev/l5r-emperor/issues/1866)
has a [runnable Mac preview and build instructions](../../src/L5R.iPad/README.md).
The shared C++23 table and Metal renderer show ten pinned faces and two
backs in a lantern-lit hall. Drag, cancel, fan, bow, inspect a stack and
trigger fire on the cloth. The table is a local interaction study.

- **Rendering.** Reviewed 1440 × 1080 Mac Metal captures of the table,
  lifted card, enlarged pair and fire. Xcode 26.6 with SDK 26.5 and
  CMake 4.5.2 compiled unsigned device and simulator targets. No simulator
  runtime or physical iPad was available. Signing, touch feel, frame
  times, latency and memory measurements remain open.
- The Mac host probe now creates and joins a starter room directly via
  URLSession. Two device keys perform mutual TLS using OpenSSL 3.5.10.
  Both seats agree on commitments, the creator reconnects before revealing,
  and both player values are verified. This passed against the current
  C# referee on Mac and Windows via loopback or a private SSH tunnel.
  A wrong referee pin failed authentication. The C# harness supplies
  fixtures and starts the test server. The native v7 hello, commit and
  reveal match Core at 64 bytes each. No server or wire changes.
- The portable codec and Apple transport compile for both iPad SDKs.
  The next step is decoding each player's first state and verifying card
  openings before any face is displayed. Integrate signed device transport,
  Keychain recovery and hosted referee trust before testing the Shinden
  choice with the released Windows application. Neither prototype has
  passed device acceptance yet.

## The first playable interaction

Use the Shinden Asahina scenarios in
[PublishedTests](../../tests/L5R.Core.Tests/PublishedTests.cs) as a repeatable
fixture. Crane has 10 Honor and an honorable Asahina Yasutora. Lion has
Ikoma Shika. Run both endings, then swap devices and seats.

| Step | Crane on iPad | Lion on Windows |
| --- | --- | --- |
| Aim | Tap the Stronghold's Open action, choose Yasutora and drag a gold line to Shika. Tap targeting works too. | Sees the unchanged table. Drafts are local. |
| Confirm | Submit once. On acceptance, Yasutora bows and the table says Lion is choosing. | Sees the cost and the two choices. |
| Interrupt | Lock and reopen the iPad while Lion is deciding. Rejoin the same seat and inspect the cards. | Retains the choice. Also test answering while Crane is away. |
| Bow | Crane stays at 10 Honor. | Shika bows. His marker explains why he cannot straighten this turn. |
| Honor instead | Gold ink marks the change from 10 to 11. | Shika stays upright. |

In this fixture Lion takes the next action after either outcome. The
client reads priority, modifiers and totals from the new view. Repeat
with a dishonorable performer using [the replacement case](../../tests/L5R.Core.Tests/HonorActionTraitTests.cs)
to catch an animation that awards Honor simply because Lion chose that option.

## First two prototypes

1. **Ten cards on real hardware.** Start a CMake project under
   `src/L5R.iPad/` with an Xcode app target, a portable C++23 library
   and host tests. Record the test iPad model, OS, display rate, Xcode
   version and signing prerequisites. Render ten locally supplied scans
   on navy cloth with a movable hand, stack, bow, zoom and one original
   elemental effect. Use synthetic faces in automated tests. Measure
   frame times, touch response and peak memory on the device. Verify a
   complete interaction without a mouse, including cancellation.
2. **A room with minimal controls.** Build a small C++ session test
   client independent of Metal. Exercise it first against a local
   referee with synthetic decks, then in the signed app against a
   compatible hosted referee and the [released Windows build](../../deploy/released-game.txt).
   Create and join in each direction, deal, exchange moves, interrupt
   a choice, reconnect and rematch. Record versions and outcomes without
   seat data. Resolve any transport mismatch here before building more UI.

The experiments can proceed independently. Their integration milestone
is the two-screen interaction above, using the real session and renderer.

## Client boundaries

| Proposed component | Responsibility | First evidence |
| --- | --- | --- |
| C++ table model | Hold an immutable player view, selection, local drafts and camera. Translate touches into offered commands. | A new view invalidates a stale draft. A cancelled drag sends nothing. |
| C++ session | Own a seat, compact messages, connection state, deal verification, command acknowledgements and rematches. | Host tests exchange fixtures with the C# implementation in both directions. |
| Metal renderer | Draw card meshes, contact shadows, piles, material highlights, text and effects. | A recorded sequence reaches the same visible state with motion on, off or interrupted. |
| UIKit and Objective-C++ | Connect touch, safe areas, app lifecycle, Files, sharing, audio and Keychain to C++. | An app switch hides the hand. A cold launch recovers the saved seat. |
| Existing Core and server | Resolve legality, choices, payments, Honor, hidden information and victory. | Both devices agree on all public consequences while each sees only its own permitted information. |

Keep Objective-C++ at the platform boundary. Test the C++ session and
gestures without a GPU. Leave the desktop build and exports independent
of Xcode. No new game messages or server deployments are planned.

## Interoperability checklist

Treat [MatchSession](../../src/L5R.Client/MatchSession.cs) and the
[recorded contract](../../tests/L5R.Client.Transport.Tests/online-contract.txt)
as the reference. At baseline `0ad5808a` the protocol and oldest accepted
version are both 7. Read the current contract at implementation time.

- **Before reserving a seat**, follow [OnlineVersion](../../src/L5R.Core/OnlineVersion.cs)
  and the binary health report. Match content and accepted protocol
  versions. Give an incompatible player an iPad update path. Build dates
  can differ. Keep desktop self-update code out of the app.
- **Prove the sealed connection early.** Follow [SealedConnection](../../src/L5R.Core/SealedConnection.cs),
  including the outer WebSocket, mutually authenticated TLS stream and
  inner WebSocket framing. Use maintained libraries and verify referee
  identity. Stop on failed authentication. Store seat secrets in Keychain.
  Share only the room code.
- **Test byte compatibility.** Generate deterministic synthetic examples
  with [OnlineCodec](../../src/L5R.Core/OnlineCodec.cs). Compare encoded
  bytes and decoded values for hello, deck, deal, state changes, nested
  choices, refusal and rematch. Cover catalogue agreement and fallback,
  word indices, padding, size limits and per-connection history. Reset
  the encoder and decoder on reconnect.
- **Verify before displaying.** Match [FairDeal](../../src/L5R.Core/FairDeal.cs)
  and [sealed card checks](../../src/L5R.Core/SealedDecks.cs). Keep each
  seat's view separate. An unseen card gets a back throughout flight,
  focus and inspection. Test both seats' frames, labels, history and
  diagnostics for accidental disclosures.
- **Send intentions once.** Bind offered commands, including nested
  Focus options, to the authenticated viewer and current view version.
  Track the request and game. On a disconnect after Confirm, reconcile
  with the fresh state before allowing another action. Ignore stale
  callbacks and clear pending effects on a new game. Respect server timeouts.

For implementation PRs, run the C++ tests and the existing transport
and server suites. Check the [traffic baseline](../../tests/L5R.Server.Tests/online-traffic.txt)
and run `bash tools/check.sh --skip-client` for network changes.
Use [the released-game check](../../tools/check-released-game.sh) before
server updates. Record the separate physical iPad versus Windows result.

## How a turn should feel

Preserve complete card faces, the fortress hall, lacquer, WeatheredQuill
headings and sparse information around the cards. Keep the four province
lanes aligned. Open decisions near the player's hand, clear of system
gestures. Allow inspection without losing a selection or payment.

| Moment | Treatment | Initial timing target |
| --- | --- | --- |
| Handle | Fan the hand by touch. Lift above the fingertip with a slight bend and soft shadow. Hold for an upright scan and live modifiers. | Follow touch immediately, settle in 80–120 ms |
| Assign | Show dashed blue army drafts and gold ability targets. Tap a stack count to spread attachments. Provide tap alternatives, Undo draft and Confirm. | No delay before editing |
| Pay or recruit | Rotate whole Holdings, keep numbers upright and group Gold ticks into one sound. Land the recruit with a paper tap. | 180–320 ms |
| Resolve | Follow a ranged attack from source to target. Show a prevented hit dispersing against a seal. Explore embers, water ripples, stone chips, wind trails and fading ink for the five Rings. | 350–600 ms |
| Duel or break a province | Bring the existing Crimson Standoff sequence to touch. Keep Focus faces private until permitted. At a province break, split the frame along its grain. | 0.8–1.2 s for the flourish |

Reserve spectacle for consequential events. An offered Reaction or
decision takes precedence over queued animation. Standard, Quick and
Reduced Motion are local settings. Preserve static markers and readable
history even when every effect is skipped.

## Decks, art and delivery

- Import and export [desktop deck text](../../src/L5R.Core/DeckFormat.cs)
  through Files. Round-trip counts, names, order and legality label.
  Resolve printings from the matching catalogue and profile. Check against
  [desktop deck review](../../src/L5R.Core/CustomPractice.cs) and show
  unsupported entries by name. The referee validates submitted decks.
  Preserve the [pinned Lion and Crane profile](../rules/LION_CRANE_COVERAGE.md).
- Verify [the existing WebP pack](../../content/catalogue-art-pack.json)
  locally. Load thumbnails for the table and full faces for inspection.
  Budget decoded texture bytes and evict unused textures under memory
  pressure. Keep new scans, seat files, signing material and builds out
  of the [public repository and releases](../PUBLIC_REPO.md).
- Start with a signed development build, then use
  [ad hoc distribution](https://developer.apple.com/help/account/devices/devices-overview/)
  for the registered test iPad. Document installation, updates and
  re-signing. Defer public distribution, a full deck editor, offline AI,
  additional pairings and any rules-engine rewrite.

## Delivery and acceptance

Provisional estimate for one experienced developer, in developer-weeks.
Re-estimate after the device and connectivity experiments. Card
implementation gaps and major platform blockers need separate estimates.

| Work | Weeks | Exit evidence |
| --- | ---: | --- |
| App, renderer and touch prototype | 4–7 | Ten-card test on the intended iPad, including a full scan, cancellation and reduced motion |
| Compatible session | 2–4 | Cross-language fixtures, sealed deal, version refusal, reconnect and rematch |
| Complete match interface | 3–5 | Shinden in both directions, deck import, payments, battles, reactions, multi-target choices, duels and victory |
| Effects and polish | 3–5 | Dense battlefield and long hand measured on device. Target 60 fps during dragging and explore 120 fps on capable screens. |
| Private beta | 2–3 | Two full games on separate networks with a deck change, sleep, Wi-Fi change and cold restart. No duplicate actions or sustained memory growth. |
| **Total** | **14–24** | **Both players can install, play, recover and rematch without developer help.** |

Start with known supported decks, then try each player's preferred list.
Include an unsupported card in a separate import test and verify the
player can identify and replace it before entering a room. During play,
test a full attachment stack, a private search and a multi-step payment
on the smallest target screen. Verify that enlarging a card and returning
to the prompt preserves the selection.

Record the exact app, Windows and referee versions, hardware, checks,
failures and remaining limitations for each trial. Ask both players
whether they could follow each other's moves and read their cards.
Keep their feedback separate from automated checks and merge status.
