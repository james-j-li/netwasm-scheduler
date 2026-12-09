# Phone audit (Timeline 0.6.1)

The performance demo and all 51 feature demos of 0.6.0 (eda4338), opened on two emulated phones in
Playwright's Chromium (`devices['iPhone 13']`, 390 x 664, and `devices['Pixel 7']`, 412 x 839, both with
touch), portrait; five demos (`create-delete`, `link-types`, `columns`, `minimap`, `assignments`) also in
landscape (750 x 342 and 863 x 360). Each "try it" step was judged against what a finger can do with
the 0.6.0 pointer code (`timeline.mjs`) and measured where it could be (page width, tap targets, box and
grid sizes).

## Before the fixes

### What a finger could do in 0.6.0

| Gesture | 0.6.0 |
|---|---|
| Swipe on the bars | `.tl-body` had `touch-action: none`: the script panned the timeline (no momentum), and the page never scrolled from it, even where the box fits its rows (scroll trapped). |
| Swipe that starts on a bar | Dragged the bar at once: every scroll that started on a bar moved it (accidental drags). |
| Drag on empty space | Panned: no way to create an event by touch. |
| Long press (520 ms, fixed) | Opened the host's menu where one is set; nothing else. Browser long-press menu not suppressed on Android when a bar was under the finger. |
| Tap a bar | Selected it. A second tap within 450 ms renamed in place; no way to ask the host's editor. |
| Resize | 12 px zones inside each end of a bar: a bar under about 40 px could not be resized, and the zones sat under the finger's own bar. |
| Link dots | 8 px dots with a 24 px hit area, 7 px past each end; on a short bar the two dots and the finger covered each other. |
| Hover (card, chain, sibling outline, link-type pill, broken-link amount) | Never shown: `Hovered` was not set by touch, the card only opened on hover. |
| Modifiers (Alt-drag pin, Shift-drag whole split event, Shift-drag band, Ctrl+click several, Alt+click milestone) | No touch route. |
| Keys (Delete, F2, Ctrl+Z/C/X/V, arrows, L, Enter, `.`, `,`, H) | No touch route except where a demo had a button. |
| Pinch | Zoomed about the fingers' midpoint (worked). Double tap: nothing. |
| Grid row menu (`OnRowContextMenu`) | Right-click only. |
| Column / pane resize edges, minimap edges | 7-8 px wide. |

### Layout (both phones)

| Check | 0.6.0 |
|---|---|
| Sideways page scroll | 49 of 51 demo pages were 416-417 px wide (the pager's two links have `min-width: 12rem`); the performance demo 520 px (the zoom presets row). Index and `big-data` fit. |
| Tap targets under 44 px | Every page: the top bar's buttons, the demo select, Reset, Copy, every demo control (6 to 19 per page; about 30 px high); the performance demo's 45 toolbar controls; grid sort headers, chevrons (16 px), histogram toggles (18 px). |
| Grid width | 220 px of a 358-380 px box on 47 demos (140-160 px of time left); `columns` 630 px, `groups` 276, `row-menu` 270, `filter` 250: the timeline was off screen; performance demo 510 px of 390-412: no bar visible. |
| Box height | Fitted to rows (144-432 px); `minimap` 344 px was taller than the landscape screen (342 px). Performance demo: 113 px (iPhone 13) and 288 px (Pixel 7) of timeline under a toolbar that wrapped to seven lines. |
| Popups | The gallery's menu clamps to the window; the timeline's hook points were not clamped (a long press near the right edge put a host menu off screen in hosts that do not clamp). |
| Safe areas | No `viewport-fit=cover` and no insets (landscape notch over the rail select and the toolbar). |
| Header pills | `.tl-range-label span` stuck at `left: calc(220px + 0.4rem)`: wrong under any other grid width. |

### Per demo (0.6.0)

Common to every demo with a timeline (not repeated below): T1 swipes drag bars and trap the page; L1 the page
scrolls sideways (all but `create-delete`); L2 tap targets under 44 px; L3 the grid takes 220 px or more.

| Demo | What works by touch | What fails | Fix (0.6.1) |
|---|---|---|---|
| Performance demo | Tap to select, drag a bar, pinch, long-press menu | Page 520 px wide; toolbar 7 lines, timeline 113-288 px; grid 510 px hides every bar; create, resize of short bars, editor, keys | Toolbar one scrolling row under 640 px; compact grid; long press to move or create; handles; tap a selected bar for the editor |
| create-delete | - | Create by drag (pans); Delete is a key | Long press on empty space, then drag; "Delete selected" button; Undo button |
| rename | Double tap renames | F2 | Tap a selected bar: rename (no `OnEditRequest`) |
| move-resize | Drag (immediate) | Edge zones too small on short bars | Long press to move; resize handles on the selected bar |
| keyboard | Tap to select | Every step is a key | Key buttons (→, ↓, +) on the demo, touch wording |
| undo-redo | Buttons | Rename needs F2/double click; resize | Tap a selected bar; handles |
| read-only-veto | Drag onto Monday | Delete key | "Delete selected" button |
| hooks | Long press opens the menu | Shift+Enter (editor) | Tap a selected bar asks `OnEditRequest` |
| bar-styles | Buttons | - | - |
| density | Buttons | - | - |
| dependency-modes | Buttons | Hover step | Tap sets `Hovered` (hover equal) |
| theming | Buttons | - | - |
| bar-content | Comfortable button | `.` key | `.` button |
| link-drag | Dot drag (small) | L, ], Enter | 44 px dot hit areas; key buttons |
| link-types | Dot drag (small; dots cover each other on short bars) | Start dot on a narrow bar | Dots stacked above a narrow bar |
| link-select | - | A line is 5 px to hit; double click; Delete | 12 px hit for a finger; double tap; Delete button |
| loop-refusal | Code button | L, arrows, Enter | Key buttons |
| critical-path | Toggle | Hover step | Tap sets `Hovered`; card for the selected bar |
| constraints | Drag | Hover step | Tap; card |
| deadlines | Resize hard | Hover step | Handles; tap; card |
| pinned | Drag | Alt-drag; hover step | `TouchActions.PinHere` ("Pin on next drop" button); tap |
| backward | Buttons | Resize of Rehearse | Handles |
| alap | Buttons | Resize | Handles |
| conflict-prompts | Popups | Resize, dot drag, drop | Handles, dots, long-press move |
| time-ranges | Buttons | - | - |
| progress | Grip (12 px, under the finger) | `.` key | Grip has `touch-action: none`; `.` button |
| milestones | Diamond drag | Alt+click | Long press on empty space: menu with "Add a milestone here" (`TouchActions.Milestone`) |
| multi-select | - | Ctrl+click, Shift+drag, Delete, Ctrl+Z | Selection mode (long press, then tap others); long-press drag on empty space in selection mode draws the band; Delete button |
| clipboard | - | Ctrl+click, Ctrl+C/V/X | Selection mode; Copy, Cut, Paste buttons |
| assignments | Drags | Hover outline step | Tap outlines the siblings and sets `Hovered` |
| effort-driven | Buttons | - | - |
| split-events | Part drag | Shift-drag | `TouchActions.MoveWhole` ("Move whole on next drag" button) |
| buffers | Buttons | - | - |
| calendars | Drag | Hover | Tap |
| work-hours | Button | Resize; hover | Handles; tap |
| holidays | Buttons, drag | - | - |
| levelling | Buttons | - | - |
| level-options | Buttons | - | - |
| change-log | Drag | Link dot small | Dots |
| server | Drag, button | - | - |
| columns | Header tap sorts | Grid 630 px: no timeline; 7 px column edge | Compact grid with expand handle; 24 px edges for fingers |
| filter | Typing, buttons | Grid 250 px | Compact grid |
| groups | Chevron (16 px) | Grid 276 px | Compact grid; 44 px chevron hit |
| tree | Chevron | Grid | Same |
| row-menu | - | Right-click only | Long press on a grid row or group header calls `OnRowContextMenu` |
| layouts | Buttons | - | - |
| zoom | Pinch, slider, presets | Ctrl+wheel wording | Touch wording: pinch; double tap zooms in |
| minimap | Frame drag | 8 px edges; box taller than a landscape screen | 24 px edges for fingers; box capped to the screen |
| summary | Buttons, drag | - | - |
| histograms | Toggle (18 px, shown on hover or focus) | Hover-only icon | Shown on the tapped row with a 44 px hit area |
| find | Typing, Enter on the on-screen keyboard | - | - |
| big-data | Links | - | - |

## After the fixes (0.6.1)

Measured on the same two phones with `PHONE=1 node bench/demos.mjs` (32 checks) and the touch section of
`bench/timeline.mjs` (9 checks at 20,050 events on a Pixel 7), all by CDP touch events, no mouse.

### What a finger does in 0.6.1

| Gesture | 0.6.1 |
|---|---|
| Swipe, anywhere | Native scroll with momentum (`touch-action: pan-x pan-y`); the page scrolls on past the box. A swipe that starts on a bar scrolls and moves nothing (checked: 900 → 1,106 px, status unchanged). |
| Tap a bar | Selects it; card, resize handles at both ends and the link dots (44 px hit areas, measured 44 x 45 px), siblings outlined, `Hovered` set. Tap the selected bar: `OnEditRequest`, else rename. |
| Long press a bar (`EventLongPressDelay`, 450 ms) | Lifts it (shadow, vibration); drag moves it (several when selected), with edge scrolling; released still: selection mode and `OnContextMenu` (`Touch`, `Actions`). |
| Long press empty space (`SelectLongPressDelay`) | Drag draws a new event (a band in selection mode); released still: the menu (milestone, paste). |
| Modifiers | `TouchActions` through the menu or buttons: `SelectSeveral`, `PinHere` (Alt-drag), `MoveWhole` (Shift-drag), `Milestone` (Alt+click), `Paste`, `Copy`, `Cut`, `Rename`, `Edit`, `Delete`, `Unpin`. |
| Keys | Demo buttons where a key is truly needed (Delete selected, → ↓ +, L ] ↑ Enter, `.`, Copy, Cut). |
| Pinch; double tap | Zooms about the fingers (6 → 22 px an hour); a double tap on empty space zooms one preset in. A line is 12 px to hit for a finger. |
| Grid | Long press a row's name: `OnRowContextMenu`. Chevrons, sort headers and edges have 44 px (24 px for edges) targets on coarse pointers. |

### Layout (both phones)

| Check | 0.6.1 |
|---|---|
| Sideways page scroll | None: all 55 demo pages, the index and the performance demo are exactly the screen's width (390 and 412 px). |
| Tap targets | 44 px controls under `(pointer: coarse)` in both apps; the top bar is one line (Source hidden, "Performance" short). |
| Grid width | Compact under 640 px: the first column only, about a third of the box (96-140 px), › opens every column over the bars squeezed to fit, ‹ folds them. |
| Box height | Fits its rows, capped at `max(240px, 72vh)`; every demo's timeline is on screen (100 px or taller, inside the width). Performance demo: 704 px of timeline on a Pixel 7; its toolbar is one row that scrolls. |
| Popups | Every hook point is kept where a 320 x 300 px popup fits (the performance demo's long-press menu: 84-361 px of 412). |
| Safe areas | `viewport-fit=cover` and `env(safe-area-inset-*)` padding in both apps. |
| Frames | Swiping by touch at 20,050 events: 0 of 355 frames over 33 ms. |

### Per demo (0.6.1)

Every row of the table above now has its fix in place; each demo's steps carry touch wording (`DemoStep.Touch`, shown
on touch screens), and one step per group is played by a finger in CI (create-delete, bar-styles, link-drag with edge
scrolling, constraints, multi-select, split-events, levelling, columns through the compact grid, zoom by pinch, and the
four Touch demos). New: `touch-gestures`, `long-press-settings`, `compact-grid`, `multi-select-mode`.

Left as they are: with six or more columns the opened compact grid squeezes them (values clip, headers shorten), so a
host with a wide grid may want fewer columns on a phone; `minimap` and `histograms` steps keep their desktop wording,
which reads the same for a finger; the haptic only works where the browser allows `navigator.vibrate` (not iOS Safari).
