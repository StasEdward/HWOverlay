# Cards graph choice Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the user mark one value or sensor per category of the Cards panel as its graph.

**Architecture:** A new `cardsGraphs` map in the settings; `CardsView` picks the graphed item per category and
scales its line by the quantity; `PanelTree` marks and unmarks it, and the settings window offers it on right click.

**Tech Stack:** .NET 10, C#, xUnit, Windows Forms (settings window), Direct2D (overlay).

**Spec:** `docs/superpowers/specs/2026-12-17-cards-graph-choice-design.md`

## Global Constraints

- One graph per category; a category missing from `cardsGraphs` behaves exactly as before (all current tests stay green).
- Graphable: `temp`, `load`, `clock`, `power` of `cpu`, `gpu`, `igpu`, and any sensor id of any category.
- Scale: Load and Level 0–100; Temperature by data, at least 20 wide; other quantities by data, at least max(10 % of |middle|, 1) wide.
- Title "<name>, last 60 s"; new cards of other categories use `Accent.Neutral` and have no lines below the graph.

## Review Focus

- Marked sensor missing now (other PC, unplugged disk): the card falls back to today's behaviour, no crash.
- Marked item not in `cardsSensors` (hand-edited file): still drawn, and shown checked in the window.
- Unchecking the marked item, or its whole device, removes the mark.
- A disk polled every 60 s: the line keeps its points (history uses the device's poll period).
- Changing the mark to another item: the line starts afresh, never mixes two sensors.

---

### Task 1: Graph choice in the cards

**Files:**
- Modify: `src/HWOverlay.Core/Settings/AppSettings.cs`, `src/HWOverlay.Core/Views/CardsView.cs`, `src/HWOverlay.Core/Views/Panel.cs`
- Test: `tests/HWOverlay.Core.Tests/CardsViewTests.cs`

**Interfaces:**
- Produces: `AppSettings.CardsGraphs : Dictionary<string, string>` (required, default `[]`, doc comment: category key to a ready-made value or sensor id drawn as the card's graph).
- Produces: `Panel.CanGraph(Category category, string item) : bool`.
- Produces: `CardsView.Range(Quantity quantity, IReadOnlyCollection<float> values) : (double Low, double High)` (internal).

- [ ] **Step 1: Failing tests** in `CardsViewTests`, on `Fixture.Snapshot()` unless noted:
  - `Marked_sensor_replaces_the_processor_graph`: `cardsGraphs = { gpu: "/gpu-nvidia/0/temperature/2" }` → GPU card title `"GPU Hot Spot, last 60 s"`, Main `"52°C"`, Load still on the right, Extra contains `"Temperature: 41°C"` and not the hot spot.
  - `Marked_power_moves_off_the_right_side`: `{ cpu: "power" }` → title `"CPU power, last 60 s"`, Main `"17 W"`, `Power` null, Extra has `"Temperature: 38°C"`.
  - `Marked_board_sensor_gets_its_own_card`: `CardsItems` with `board`, `{ board: Chipset }` → a `GraphCard` titled `"Chipset, last 60 s"`, `Accent.Neutral`, empty Extra; list card has no Chipset row.
  - `Missing_marked_sensor_falls_back`: `{ cpu: "/gone/1" }` → title `"CPU temperature, last 60 s"`.
  - `Changing_the_mark_starts_a_new_line`: build twice with different marks → one point.
  - `Range_*`: load `[10, 20]` → (0, 100); temperature `[60, 62]` → (51, 71); clock `[1000, 1010]` → width 100.5 around 1005; fan `[0, 0]` → (-0.5, 0.5).
  - `Disk_line_keeps_minute_old_points`: storage sensor marked, two snapshots 60 s apart with default periods → 2 points.
- [ ] **Step 2:** `dotnet test tests/HWOverlay.Core.Tests` → new tests fail (compile errors first).
- [ ] **Step 3: Implement.** In `CardsView`: per category resolve the mark (`Panel.CanGraph` and a current value, otherwise unmarked); `Track(string Item, Quantity Quantity)` keyed by category key, replaced when either changes; history period by device kind (Board → `Periods.Board`, Storage → `Periods.Storage`, else `Fast`) and `ReadAt` of the sensor's device; `Line` uses `Range`.
- [ ] **Step 4:** `dotnet test` → all green, 204 old tests included.
- [ ] **Step 5:** Commit "Cards: draw the marked value or sensor as the graph".

### Task 2: Marking in the settings window

**Files:**
- Modify: `src/HWOverlay.Core/Views/PanelTree.cs`, `src/HWOverlay.Settings/SensorTree.cs`, `src/HWOverlay.Settings/MainForm.cs`
- Test: `tests/HWOverlay.Core.Tests/PanelTests.cs`

**Interfaces:**
- Consumes: `AppSettings.CardsGraphs`, `Panel.CanGraph`.
- Produces: `PanelNode` gains `bool Graph = false, bool Graphable = false` (last, optional); `PanelTree.SetGraph(OverlayView view, Snapshot s, AppSettings settings, PanelNode node) : AppSettings`; `SensorTree.GraphToggled : Action<PanelNode>`.

- [ ] **Step 1: Failing tests** in `PanelTests`:
  - `Marking_a_sensor_checks_it_and_sets_the_graph`: SetGraph on HotSpot (Cards) → `CardsGraphs["gpu"] == HotSpot`, node `Checked` and `Graph`.
  - `Marking_another_item_moves_the_mark` and `Marking_the_marked_item_again_clears_it`.
  - `Unchecking_the_marked_item_clears_the_mark`, also through its device node.
  - `Only_cards_values_and_sensors_are_graphable`: Minimal tree has no `Graphable`; Cards `fan/all`, `ram/used` not graphable; `cpu/temp` and sensors are.
  - `Hand_marked_item_shows_checked`; `Reset_clears_the_marks`.
- [ ] **Step 2:** run → fail.
- [ ] **Step 3: Implement** `PanelTree` (mark implies checked; Reset clears `CardsGraphs`). `SensorTree`: right click selects the node and, for `Graphable`, shows a menu with a checked-state item "Show as graph"; node text gets `"   (graph)"`, and `Refresh` updates the text too. `MainForm`: wire `GraphToggled` through `Change`; Cards hint adds "Right-click a value or a sensor to draw it as the graph."
- [ ] **Step 4:** `dotnet test` and `dotnet build` → green.
- [ ] **Step 5:** Commit "Settings window: mark the graph of a Cards category".

### Task 3: Drawing and documentation

**Files:**
- Modify: `src/HWOverlay.App/Rendering/CardsRenderer.cs`, `README.md`

- [ ] **Step 1:** In `DrawGraph`, shrink the big number when it would run into the values on the right (available width = right edge minus the widest side value minus a gap).
- [ ] **Step 2:** README: `cardsGraphs` row in the settings table, with an example, and a sentence on the right click in the settings window.
- [ ] **Step 3:** Check in the demo: `HWOverlay.exe --demo <probe.json> 3 <folder>` with a settings file marking `cpu: clock` and a board sensor; look at `Cards.bmp`.
- [ ] **Step 4:** Commit "Cards: fit a long big number; document cardsGraphs".
