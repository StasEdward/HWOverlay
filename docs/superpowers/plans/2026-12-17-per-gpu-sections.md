# Per-GPU sections Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One section per graphics card in the settings window and both panels, keyed by device id.

**Architecture:** `Panel.Categories(view, snapshot)` builds the GPU sections from the snapshot; a `Category` carries the
id of its card. `Panel.Rows` expands the old `gpu`/`igpu` keys, and `Panel.Selected`/`Panel.Graph` fall back to the
old key's choice. `PanelTree` writes the old keys out as ids on the first change to a panel.

**Tech Stack:** .NET 10, C#, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-17-per-gpu-sections-design.md`

## Global Constraints

- Old `settings.json` files keep showing the same thing: `gpu` = every card, `igpu` = every built-in graphics.
- Category keys of cards are device ids, compared case-insensitively like the other keys.

## Review Focus

- A section whose card is gone: no row, no card, no crash; its choice stays in the file.
- `gpu` listed together with a card's own id: that card appears once, where its id is.
- Two identical cards: distinct labels ("RTX 5080", "RTX 5080 #2") and separate choices.
- The 12V connector and its polling still work with `gpu` replaced by ids.
- The poll loop reads a card listed only by its id, and does not read a card no section needs.

---

### Task 1: Sections from the snapshot

**Files:** `src/HWOverlay.Core/Views/Panel.cs`, `src/HWOverlay.Core/Views/KeyMetrics.cs`; tests `tests/HWOverlay.Core.Tests/GpuSectionsTests.cs`.

**Interfaces (produces):**
- `Category` gains `string? Device = null` (the card's id).
- `Panel.Categories(OverlayView view, Snapshot s)`, `Panel.Find(OverlayView view, string key, Snapshot s)`.
- `Panel.Rows(OverlayView view, AppSettings settings, Snapshot s) : string[]` with `gpu`/`igpu` expanded; the old
  `Panel.Rows(view, settings)` stays raw for polling.
- `KeyMetrics.Gpu(Snapshot s, string deviceId) : Metrics?`; `KeyMetrics.ShortName(DeviceInfo d) : string`.
- `KeyMetrics.RequiredDevices` takes card ids as items.

- [ ] Tests: sections of an AMD+NVIDIA PC (labels "RTX 5080", "Radeon iGPU"; order cards then built-in); names table
  (`NVIDIA GeForce GTX 1650`→`GTX 1650`, `Intel(R) UHD Graphics 770`→`UHD 770`, `AMD Radeon RX 9070 XT`→`RX 9070 XT`,
  `AMD Radeon 780M Graphics`→`Radeon 780M`, `Intel(R) Arc(TM) B580 Graphics`→`Arc B580`); twins get `#2`; `gpu` expands
  to cards not listed by id; legacy choice applies to every card; RequiredDevices with an id.
- [ ] Implement, run, commit.

### Task 2: Panels and settings window

**Files:** `MinimalView.cs`, `CardsView.cs`, `PanelTree.cs`, `src/HWOverlay.App/App.cs` (unchanged API), tests in
`PanelTests.cs`, `CardsViewTests.cs`, `KeyMetricsTests.cs`, `ArrangeTests.cs`.

- [ ] Tests: Minimal shows one row per card; Cards one card per card; a change in the window writes ids and drops
  `gpu`; a card that is gone shows nothing; existing tests move from `gpu`/`igpu` to ids and short names.
- [ ] Implement, run all tests, commit.

### Task 3: Documentation and a check with the user's sensors

- [ ] README: sections per card, keys by id, `gpu`/`igpu` meaning.
- [ ] Demo run on a recording made from the user's `catalog.json` (AMD iGPU + RTX 5080): two sections, RTX 5080 with
  its load.
- [ ] Commit.
